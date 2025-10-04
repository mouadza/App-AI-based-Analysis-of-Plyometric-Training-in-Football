using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.VisualBasic;           // (kept, in case you still want InputBox for CSV later)
using Microsoft.Win32;
using OpenCvSharp;

// NEW
using Project_Stage.DataSet;
using Project_Stage.Models;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Project_Stage.Views
{
    public partial class SquatJumpWindow : System.Windows.Window
    {
        private Process pythonProcess;
        private CancellationTokenSource streamCts;
        private Task streamTask;

        private const string Host = "127.0.0.1";
        // Use distinct ports from Lateral Bounds to avoid clashes
        private const int Port = 5061;
        private const int CtrlPort = 5062;

        // Charts
        private LineSeries squatDepthSeries;
        private LineSeries jumpHeightSeries;
        private LineSeries flightSeries;
        private LineSeries gctSeries;

        private const int MaxRepsPoints = 300;

        // add one point per rep gate
        private int? _lastPlottedLandingF = null;

        // running state
        private bool _running = false;

        // track last payload + counts
        private MetricsPayload _lastPayload;
        private int _lastSquats = 0, _lastJumps = 0;

        // session meta
        private DateTime _sessionStart;
        private string _sessionSource = "";

        // ===== DB context & current coach (like Lateral_Bounds) =====
        private readonly TrainingContext _db;
        private readonly Coach _coach;

        private SpeechSynthesizer synthesizer = new SpeechSynthesizer();

        private enum Severity { Info, Good, Coach, Warn, Critical }

        private bool _sessionStarted = false;


        private Severity _lastSeverity = Severity.Info;
        private DateTime _lastSpokenAt = DateTime.MinValue;
        private readonly TimeSpan _speakCooldown = TimeSpan.FromMilliseconds(1200);
        private string _lastSpokenText = "";
        private readonly Dictionary<Severity, Brush> severityColors = new()
        {
            { Severity.Info, Brushes.White },
            { Severity.Good, Brushes.LimeGreen },
            { Severity.Coach, Brushes.DeepSkyBlue },
            { Severity.Warn, Brushes.Orange },
            { Severity.Critical, Brushes.Red }
        };

        public SquatJumpWindow()
        {
            InitializeComponent();

            squatDepthSeries = new LineSeries { Title = "Squat Depth (cm)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            // If you want a chart control for squat depth, add it to XAML and bind series there.
            // Example (if you added squatDepthChart in XAML): squatDepthChart.Series = new SeriesCollection { squatDepthSeries };

            jumpHeightSeries = new LineSeries { Title = "Jump Height (cm)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            jumpHeightChart.Series = new SeriesCollection { jumpHeightSeries };

            flightSeries = new LineSeries { Title = "Flight (ms)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            flightChart.Series = new SeriesCollection { flightSeries };

            gctSeries = new LineSeries { Title = "GCT (ms)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            gctChart.Series = new SeriesCollection { gctSeries };

            synthesizer.SelectVoice("Microsoft David Desktop");
            synthesizer.Rate = 2;
            synthesizer.Volume = 100;

            SetRunning(false);
        }

        // Overload so you can pass DB + Coach from Login/Dashboard like you do for Lateral_Bounds
        public SquatJumpWindow(TrainingContext db, Coach coach) : this()
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _coach = coach ?? throw new ArgumentNullException(nameof(coach));
        }

        // ======= UI STATE =======
        private void SetRunning(bool running)
        {
            _running = running;
            AnalyzeButton.IsEnabled = !running;
            LoadBtn.IsEnabled = !running;
            StopButton.IsEnabled = running;
            if (SaveButton != null) SaveButton.IsEnabled = running;
            if (FullFeedbackBtn != null)
                FullFeedbackBtn.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        }

        // ======= BUTTONS =======
        private async void LoadVideo_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog { Filter = "Video files (*.mp4;*.avi;*.mov;*.mkv)|*.mp4;*.avi;*.mov;*.mkv" };
            if (ofd.ShowDialog() == true)
            {
                var ok = await StartPythonAsync(ofd.FileName);
                if (ok)
                {
                    StartClientReader();
                    SetRunning(true);
                }
            }
        }

        private async void AnalyzeButton_Click(object sender, RoutedEventArgs e)
        {
            var ok = await StartPythonAsync("0"); // webcam
            if (ok)
            {
                StartClientReader();
                SetRunning(true);
            }
        }

        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopButton.IsEnabled = false;
            await StopGracefullyAsync();
            ResetUi();
            SetRunning(false);
        }

        // ======= SAVE: pick player -> stop -> save to DB -> reset =======
        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            SaveButton.IsEnabled = false;
            try
            {
                if (_db == null || _coach == null)
                {
                    MessageBox.Show("Database or coach not set. Use the constructor that takes (TrainingContext, Coach).",
                        "Missing context", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // 1) Pick player (same UX as your Lateral_Bounds)
                var picker = new PlayerPickerDialog(_db, _coach,"Squat Jump");
                picker.Owner = this;
                if (picker.ShowDialog() != true || picker.SelectedPlayer == null)
                {
                    SaveButton.IsEnabled = _running; // restore state if user cancelled
                    return;
                }
                var selectedPlayer = picker.SelectedPlayer;

                // 2) Stop backend cleanly so the last rep's GCT can finalize
                await StopGracefullyAsync();

                // 3) Save to DB
                await SaveToDatabaseAsync(selectedPlayer);

                MessageBox.Show("Session saved to database.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Save failed:\n" + ex.Message, "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                ResetUi();
                SetRunning(false);
            }
        }

        // ======= START / STOP BACKEND =======
        private async Task<bool> StartPythonAsync(string sourceArg)
        {
            StopPython();

            string pythonPath = @"C:\anaconda\envs\plyometric-env\python.exe";
            string scriptPath = @"C:\Users\hp\Desktop\Projet Stage UXVCenter\AI-based-Analysis-of-Plyometric-Training-in-Football\Code\Project_Stage\Project_Stage\PythonScripts\squat_jump_tracker.py";

            if (!File.Exists(scriptPath))
            {
                string alt = Path.Combine(Path.GetDirectoryName(scriptPath) ?? "", "squat_jump_tracker.py");
                if (File.Exists(alt)) scriptPath = alt;
            }

            if (!File.Exists(pythonPath)) { MessageBox.Show("❌ Python not found:\n" + pythonPath); return false; }
            if (!File.Exists(scriptPath)) { MessageBox.Show("❌ Script not found:\n" + scriptPath); return false; }

            var psi = new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = $"\"{scriptPath}\" \"{sourceArg}\" {Port} --ctrl_port {CtrlPort}",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            pythonProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
            pythonProcess.OutputDataReceived += (_, e2) => { if (!string.IsNullOrWhiteSpace(e2.Data)) Debug.WriteLine("PY OUT: " + e2.Data); };
            pythonProcess.ErrorDataReceived += (_, e2) => { if (!string.IsNullOrWhiteSpace(e2.Data)) Debug.WriteLine("PY ERR: " + e2.Data); };

            try
            {
                pythonProcess.Start();
                pythonProcess.BeginOutputReadLine();
                pythonProcess.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ Failed to start Python:\n" + ex.Message);
                return false;
            }

            await Task.Delay(300);   // small grace period

            // reset plotting + session state
            _lastPlottedLandingF = null;
            squatDepthSeries.Values.Clear();
            jumpHeightSeries.Values.Clear();
            flightSeries.Values.Clear();
            gctSeries.Values.Clear();

            _lastPayload = null;
            _lastSquats = _lastJumps = 0;
            _sessionStart = DateTime.Now;
            _sessionSource = sourceArg == "0" ? "webcam" : sourceArg;

            return true;
        }

        private void StartClientReader()
        {
            StopClientReader();

            streamCts = new CancellationTokenSource();
            var token = streamCts.Token;

            streamTask = Task.Run(() =>
            {
                TcpClient client = null;
                var sw = Stopwatch.StartNew();
                Exception lastEx = null;

                while (client == null && sw.Elapsed < TimeSpan.FromSeconds(30) && !token.IsCancellationRequested)
                {
                    try { var c = new TcpClient(); c.NoDelay = true; c.Connect(Host, Port); client = c; break; }
                    catch (Exception ex) { lastEx = ex; Thread.Sleep(250); }
                }
                if (client == null)
                {
                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show("Could not connect to Python stream: " + (lastEx?.Message ?? "")); SetRunning(false);
                    });
                    return;
                }

                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    var header = new byte[24]; // [Q][i][i][I][I] big-endian

                    while (!token.IsCancellationRequested)
                    {
                        if (!ReadExact(ns, header, header.Length)) break;

                        ulong frameIdx = BitConverter.ToUInt64(ToBE(header, 0, 8), 0);
                        int squats = BitConverter.ToInt32(ToBE(header, 8, 4), 0);
                        int jumps = BitConverter.ToInt32(ToBE(header, 12, 4), 0);
                        uint jpgLen = BitConverter.ToUInt32(ToBE(header, 16, 4), 0);
                        uint jsonLen = BitConverter.ToUInt32(ToBE(header, 20, 4), 0);

                        var jpg = new byte[jpgLen];
                        if (!ReadExact(ns, jpg, (int)jpgLen)) break;

                        var jsonBuf = new byte[jsonLen];
                        if (!ReadExact(ns, jsonBuf, (int)jsonLen)) break;

                        var bmp = JpegToBitmapImage(jpg);

                        MetricsPayload payload = null;
                        try
                        {
                            var opts = new JsonSerializerOptions
                            {
                                PropertyNameCaseInsensitive = true,
                                NumberHandling = JsonNumberHandling.AllowReadingFromString
                            };
                            payload = JsonSerializer.Deserialize<MetricsPayload>(new ReadOnlySpan<byte>(jsonBuf), opts);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine("JSON parse error: " + ex.Message);
                        }

                        Dispatcher.Invoke(() =>
                        {
                            // video
                            videoImage.Source = bmp;

                            // counts
                            if (SquatCountBox != null) SquatCountBox.Text = squats.ToString();
                            if (JumpCountBox != null) JumpCountBox.Text = jumps.ToString();
                            _lastSquats = squats; _lastJumps = jumps;

                            // averages
                            if (payload?.avg != null)
                            {
                                // expecting avg.depth_cm / avg.hgt_cm / avg.flt_ms / avg.gct_ms
                                AvgDepthText.Text = payload.avg.depth_cm.ToString("0.0");
                                AvgHgtText.Text = payload.avg.hgt_cm.ToString("0.0");
                                AvgFltText.Text = payload.avg.flt_ms.ToString("0");
                                AvgGctText.Text = payload.avg.gct_ms.ToString("0");
                            }
                            var depth = TryGetDouble(payload.last, "depth_cm")
                                            ?? TryGetDouble(payload.last, "squat_depth_cm"); // alt key
                            var height = TryGetDouble(payload.last, "hgt_cm")
                                      ?? TryGetDouble(payload.last, "height_cm")
                                      ?? TryGetDouble(payload.last, "jump_height_cm");
                            var flt = TryGetDouble(payload.last, "flight_ms");
                            var gct = TryGetDouble(payload.last, "gct_ms");


                            // per-rep append (once per rep)
                            if (payload != null && payload.last.ValueKind == JsonValueKind.Object)
                            {

                               
                                int? landingF = TryGetInt(payload.last, "landing_f");
                                if (landingF.HasValue && landingF != _lastPlottedLandingF)
                                {
                                    
                                    if (depth.HasValue) squatDepthSeries.Values.Add(depth.Value);
                                    if (height.HasValue) jumpHeightSeries.Values.Add(height.Value);
                                    if (flt.HasValue) flightSeries.Values.Add(flt.Value);
                                    if (gct.HasValue) gctSeries.Values.Add(gct.Value);

                                    _lastPlottedLandingF = landingF;

                                    Trim(squatDepthSeries.Values, MaxRepsPoints);
                                    Trim(jumpHeightSeries.Values, MaxRepsPoints);
                                    Trim(flightSeries.Values, MaxRepsPoints);
                                    Trim(gctSeries.Values, MaxRepsPoints);
                                }
                            }

                            // GCT update (when becomes known at next takeoff)
                            if (payload != null && payload.gct_update.ValueKind == JsonValueKind.Object)
                            {
                                var gctVal = TryGetDouble(payload.gct_update, "gct_ms");
                                if (gctVal.HasValue)
                                {
                                    gctSeries.Values.Add(gctVal.Value);
                                    Trim(gctSeries.Values, MaxRepsPoints);
                                }
                            }

                            _lastPayload = payload;

                            int repId = payload?.counts?.jumps ?? 0; // use jump count, NOT landing_f
                            var newMsg = UpdateFeedback(repId, depth,height, flt, gct); // depth can replace lateral if you want
                            if (!string.IsNullOrWhiteSpace(newMsg))
                                FeedbackText.Text = newMsg;
                        });
                    }
                }
            }, token);
        }

        private void SpeakFeedback(string feedback, Severity severity)
        {
            if (string.IsNullOrWhiteSpace(feedback)) return;
            if (DateTime.Now - _lastSpokenAt < _speakCooldown) return;
            if (feedback == _lastSpokenText) return;


            if (synthesizer.State == SynthesizerState.Speaking)
                synthesizer.SpeakAsyncCancelAll();


            synthesizer.SpeakAsync(feedback);
            _lastSpokenAt = DateTime.Now;
            _lastSpokenText = feedback;
        }

        private DateTime _lastFeedbackTime = DateTime.MinValue;
        private int _lastRepId = 0;
        private string _lastMessage = null;
        private readonly Random _rng = new Random();
        private bool _startMessageShown = false; // new flag

        private string PickRandomDifferent(string lastMsg, params string[] options)
        {
            if (options.Length == 0) return null;
            if (options.Length == 1) return options[0];

            string newMsg;
            do
            {
                newMsg = options[_rng.Next(options.Length)];
            } while (newMsg == lastMsg); 

            return newMsg;
        }

        private string UpdateFeedback(int repId, double? depth, double? height, double? flight, double? gct)
        {
            

            // --- START SESSION FEEDBACK ---
            if (!_sessionStarted)
            {
                // Only show preparation message if session hasn't started
                if (!_startMessageShown && (!depth.HasValue || !height.HasValue || !flight.HasValue || !gct.HasValue))
                {
                    string readyMsg = "Prepare yourself!";
                    FeedbackText.Foreground = severityColors[Severity.Info];
                    SpeakFeedback(readyMsg, Severity.Info);
                    _startMessageShown = true;
                    return readyMsg; // return early, do NOT update _lastRepId
                }
                else if (depth.HasValue && height.HasValue && flight.HasValue && gct.HasValue)
                {
                    // First valid rep → session officially started
                    _sessionStarted = true;
                }
            }

            // Only give feedback once per rep
            if (repId == _lastRepId)
                return null;

            _lastRepId = repId;

            string message = null;
            Severity severity = Severity.Info;

            // --- HIGH PRIORITY FEEDBACK ---

            // 1️⃣ Ground Contact Time (GCT) - critical
            if (gct.HasValue)
            {
                if (gct.Value > 500)
                {
                    message = PickRandomDifferent(_lastMessage, "Snap faster!", "Too slow on the ground!", "Explode quicker!");
                    severity = Severity.Critical;
                }
                else if (gct.Value < 400)
                {
                    message = PickRandomDifferent(_lastMessage, "Quick rebound!", "Nice speed!", "Fast reaction!");
                    severity = Severity.Coach;
                }
            }

            // 2️⃣ Squat Depth - critical for form
            if (string.IsNullOrEmpty(message) && depth.HasValue)
            {
                if (depth.Value < 30)
                {
                    message = PickRandomDifferent(_lastMessage, "Go deeper on your squat!", "Lower your hips!", "More squat depth!");
                    severity = Severity.Critical;
                }
                else if (depth.Value >= 60)
                {
                    message = PickRandomDifferent(_lastMessage, "Nice deep squat!", "Excellent depth!", "Strong squat form!");
                    severity = Severity.Coach;
                }
            }

            // 3️⃣ Jump Height / Flight
            if (string.IsNullOrEmpty(message) && height.HasValue)
            {
                if (height.Value < 20)
                {
                    message = PickRandomDifferent(_lastMessage, "Jump higher!", "Push off stronger!", "Explode up!");
                    severity = Severity.Critical;
                }
                else if (height.Value >= 50)
                {
                    message = PickRandomDifferent(_lastMessage, "Great jump!", "Awesome height!", "Fantastic lift!");
                    severity = Severity.Coach;
                }
            }

            // 4️⃣ Optional Flight Feedback (if you still want it separate)
            if (string.IsNullOrEmpty(message) && flight.HasValue)
            {
                if (flight.Value < 250)
                {
                    message = PickRandomDifferent(_lastMessage, "Increase air time!", "Jump higher!", "More lift!");
                    severity = Severity.Critical;
                }
                else if (flight.Value >= 400)
                {
                    message = PickRandomDifferent(_lastMessage, "Great air time!", "Fly higher!", "Excellent jump!");
                    severity = Severity.Coach;
                }
            }

            // --- LOW PRIORITY / motivational feedback ---
            if (string.IsNullOrEmpty(message))
            {
                message = PickRandomDifferent(_lastMessage,
                    "Solid jump, keep going!",
                    "Nice form, stay sharp!",
                    "Looking good, continue!");
                severity = Severity.Info;
            }

            _lastMessage = message;
            FeedbackText.Foreground = severityColors[severity];
            SpeakFeedback(message, severity);

            return message;
        }


        private void FullFeedbackBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_lastPayload == null || squatDepthSeries.Values.Count == 0)
            {
                MessageBox.Show("No data yet. Perform some reps first!", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Extract data
            var depth = squatDepthSeries.Values.Cast<double>().ToArray();
            var height = jumpHeightSeries.Values.Cast<double>().ToArray();
            var flight = flightSeries.Values.Cast<double>().ToArray();
            var gct = gctSeries.Values.Cast<double>().ToArray();

            // Averages
            double avgDepth = depth.Average();
            double avgHeight = height.Average();
            double avgFlight = flight.Average();
            double avgGCT = gct.Average();

            // Extremes
            double maxDepth = depth.Max(), minDepth = depth.Min();
            double maxHeight = height.Max(), minHeight = height.Min();
            double maxFlight = flight.Max(), minFlight = flight.Min();
            double minGCT = gct.Min(), maxGCT = gct.Max();

            // Rep indices (1-based)
            int bestDepthRep = Array.IndexOf(depth, maxDepth) + 1;
            int bestHeightRep = Array.IndexOf(height, maxHeight) + 1;
            int bestFlightRep = Array.IndexOf(flight, maxFlight) + 1;
            int fastestGCTRep = Array.IndexOf(gct, minGCT) + 1;

            int worstDepthRep = Array.IndexOf(depth, minDepth) + 1;
            int worstHeightRep = Array.IndexOf(height, minHeight) + 1;
            int worstFlightRep = Array.IndexOf(flight, minFlight) + 1;
            int slowestGCTRep = Array.IndexOf(gct, maxGCT) + 1;

            // --- Strengths ---
            var strengths = new List<string>();

            if (avgDepth >= 55)
                strengths.Add($"✅ Your average squat depth was {avgDepth:F1} cm — excellent range and control. Rep #{bestDepthRep} showed peak mobility and intent.");

            if (avgHeight >= 50)
                strengths.Add($"✅ Jump height averaged {avgHeight:F1} cm, with your highest on rep #{bestHeightRep}. That reflects strong concentric force and explosive power.");

            if (avgFlight >= 420)
                strengths.Add($"✅ Flight time averaged {avgFlight:F1} ms, peaking on rep #{bestFlightRep}. That indicates high takeoff velocity and vertical impulse.");

            if (avgGCT <= 380)
                strengths.Add($"✅ Ground contact time averaged {avgGCT:F1} ms — impressively fast. Rep #{fastestGCTRep} showed efficient stretch-shortening cycle usage.");

            if (!strengths.Any())
                strengths.Add("✅ You maintained consistent effort across all reps — a sign of discipline and neuromuscular control. That’s a solid foundation to build on!");

            // --- Weaknesses ---
            var weaknesses = new List<string>();

            if (minDepth < 35)
                weaknesses.Add($"⚠️ Your shallowest squat was {minDepth:F1} cm on rep #{worstDepthRep}. This may reflect limited mobility, reduced eccentric control, or lack of intent.");

            if (minHeight < 25)
                weaknesses.Add($"⚠️ Jump height dropped to {minHeight:F1} cm on rep #{worstHeightRep}. This could indicate fatigue, poor force transfer, or insufficient hip drive.");

            if (minFlight < 320)
                weaknesses.Add($"⚠️ Flight time dipped to {minFlight:F1} ms on rep #{worstFlightRep}, suggesting low takeoff velocity or incomplete triple extension.");

            if (maxGCT > 480)
                weaknesses.Add($"⚠️ Ground contact time peaked at {maxGCT:F1} ms on rep #{slowestGCTRep}. That points to delayed rebound and inefficient reactive strength.");

            if (!weaknesses.Any())
                weaknesses.Add("⚠️ No major weaknesses detected — your performance is steady and well-balanced. Great job staying consistent!");

            // --- Precision Advice ---
            var advice = new List<string>();

            if (avgDepth < 50)
            {
                advice.Add("🔧 To improve squat depth, incorporate tempo squats, pause squats, and ankle mobility drills. Focus on controlled descent and full range to build eccentric strength.");
                advice.Add("🔧 Use visual or tactile cues (e.g. box depth targets) to reinforce consistent depth across reps.");
            }

            if (avgHeight < 45)
            {
                advice.Add("🔧 To boost jump height, train concentric power with loaded jump squats, trap bar jumps, and band-resisted vertical jumps.");
                advice.Add("🔧 Emphasize hip-knee-ankle extension and arm swing coordination during takeoff.");
            }

            if (avgFlight < 400)
            {
                advice.Add("🔧 To increase flight time, focus on takeoff velocity. Use depth jumps, hurdle hops, and resisted plyometrics to improve impulse generation.");
                advice.Add("🔧 Cue full extension and aggressive push-off — aim to 'launch' rather than just jump.");
            }

            if (avgGCT > 450)
            {
                advice.Add("🔧 To reduce ground contact time, train reactive stiffness with pogo hops, drop jumps, and short-contact rebound drills.");
                advice.Add("🔧 Focus on landing mechanics — soft knees, quick transition, and minimal sinking. Cue 'land and explode'.");
            }

            if (!advice.Any())
                advice.Add("🔧 Keep up your current training — your metrics show solid control and power. Maintain consistency and gradually increase intensity for continued gains.");

            // --- Show feedback popup ---
            var feedbackWindow = new FeedbackPopup(
                string.Join("\n\n", strengths),
                string.Join("\n\n", weaknesses),
                string.Join("\n\n", advice)
            )
            { Owner = this };

            feedbackWindow.ShowDialog();
        }




        private async Task StopGracefullyAsync()
        {
            // 1) Stop reader
            StopClientReader();

            // 2) Ask Python to stop via control port
            try
            {
                using var c = new TcpClient();
                c.NoDelay = true;
                await c.ConnectAsync(Host, CtrlPort);
                using var ns = c.GetStream();
                var msg = Encoding.UTF8.GetBytes("STOP\n");
                await ns.WriteAsync(msg, 0, msg.Length);
            }
            catch
            {
                // ctrl port may not be up; ignore
            }

            // 3) small grace
            await Task.Delay(300);

            // 4) hard kill if needed
            StopPython();
        }

        private void StopClientReader()
        {
            try
            {
                streamCts?.Cancel();
                streamTask?.Wait(300);
            }
            catch { /* ignore */ }
            finally
            {
                streamTask = null;
                streamCts = null;
            }
        }

        private void StopPython()
        {
            try
            {
                if (pythonProcess != null && !pythonProcess.HasExited)
                    pythonProcess.Kill(true);
            }
            catch { /* ignore */ }
            finally
            {
                pythonProcess?.Dispose();
                pythonProcess = null;
            }
        }

        private void ResetUi()
        {
            videoImage.Source = null;

            SquatCountBox.Text = "0";
            JumpCountBox.Text = "0";
            AvgDepthText.Text = "0.0";
            AvgHgtText.Text = "0.0";
            AvgFltText.Text = "0";
            AvgGctText.Text = "0";

            FeedbackText.Text = "Comments will appear here!";
            FeedbackText.Foreground = Brushes.Gray;

            squatDepthSeries.Values.Clear();
            jumpHeightSeries.Values.Clear();
            flightSeries.Values.Clear();
            gctSeries.Values.Clear();
            _lastPlottedLandingF = null;

            _lastPayload = null;
            _lastSquats = _lastJumps = 0;
            _sessionSource = "";
        }

        protected override void OnClosed(EventArgs e)
        {
            StopClientReader();
            StopPython();
            base.OnClosed(e);
        }

        // ---------- Save to DB (like Lateral_Bounds) ----------
        private async Task SaveToDatabaseAsync(Player player)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));

            var session = new Session
            {
                PlayerId = player.PlayerId,
                CoachId = _coach?.CoachId,
                ExerciseName = "Squat & Jump",
                StartedAtUtc = (_sessionStart == default ? DateTime.UtcNow : _sessionStart.ToUniversalTime()),
                EndedAtUtc = DateTime.UtcNow
            };

            // Pull per-rep series from charts
            var depthArr = squatDepthSeries.Values.Cast<double>().ToArray(); // (optional: requires model support)
            var hgtArr = jumpHeightSeries.Values.Cast<double>().ToArray(); // jump height cm
            var fltArr = flightSeries.Values.Cast<double>().ToArray();     // flight ms
            var gctArr = gctSeries.Values.Cast<double>().ToArray();        // gct ms
            int repsCount = new[] { depthArr.Length, hgtArr.Length, fltArr.Length, gctArr.Length }.Max();

            for (int i = 0; i < repsCount; i++)
            {
                double? depth = (i < depthArr.Length) ? depthArr[i] : (double?)null;
                double? hgt = (i < hgtArr.Length) ? hgtArr[i] : (double?)null;
                double? flt = (i < fltArr.Length) ? fltArr[i] : (double?)null;
                double? gct = (i < gctArr.Length) ? gctArr[i] : (double?)null;

                session.Reps.Add(new Rep
                {
                    Index = i + 1,
                    // If you add SquatDepthCm to Rep, set it here:
                    // SquatDepthCm = depth,
                    JumpHeightCm = hgt,
                    FlightMs = flt,
                    GctMs = gct,
                    LateralCm = null // not relevant in Squat & Jump
                });
            }

            // Averages (prefer payload)
            double avgDepth = _lastPayload?.avg?.depth_cm ?? (depthArr.Length > 0 ? depthArr.Average() : 0.0);
            double avgHgt = _lastPayload?.avg?.hgt_cm ?? (hgtArr.Length > 0 ? hgtArr.Average() : 0.0);
            double avgFlt = _lastPayload?.avg?.flt_ms ?? (fltArr.Length > 0 ? fltArr.Average() : 0.0);
            double avgGct = _lastPayload?.avg?.gct_ms ?? (gctArr.Length > 0 ? gctArr.Average() : 0.0);

            session.Summary = new SessionSummary
            {
                TotalReps = repsCount,
                AvgFlightMs = avgFlt,
                AvgGctMs = avgGct,
                AvgJumpHeightCm = avgHgt,
                AvgLateralCm = null,
                // If you add AvgSquatDepthCm to SessionSummary, set it here:
                // AvgSquatDepthCm = avgDepth
            };

            _db.Sessions.Add(session);
            await _db.SaveChangesAsync();
        }


        // ---------- DTOs ----------
        private sealed class MetricsPayload
        {
            public Counts counts { get; set; }           // { squats:int, jumps:int }
            public Avg avg { get; set; }                 // averages
            public JsonElement last { get; set; }        // last rep summary
            public JsonElement gct_update { get; set; }  // when previous rep's GCT becomes known
            public JsonElement debug { get; set; }       // optional
        }
        private sealed class Counts { public int squats { get; set; } public int jumps { get; set; } }
        private sealed class Avg
        {
            public double depth_cm { get; set; }   // avg squat depth
            public double hgt_cm { get; set; }     // avg jump height
            public double flt_ms { get; set; }     // avg flight time
            public double gct_ms { get; set; }     // avg ground contact time
            public int reps { get; set; }
        }

        // ----- JSON helpers -----
        private static double? TryGetDouble(JsonElement obj, string name)
        {
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var e))
            {
                if (e.ValueKind == JsonValueKind.Number) return e.GetDouble();
                if (e.ValueKind == JsonValueKind.String && double.TryParse(e.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d)) return d;
            }
            return null;
        }
        private static int? TryGetInt(JsonElement obj, string name)
        {
            if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var e))
            {
                if (e.ValueKind == JsonValueKind.Number) return e.GetInt32();
                if (e.ValueKind == JsonValueKind.String && int.TryParse(e.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var i)) return i;
            }
            return null;
        }

        private static void Trim(IChartValues values, int max)
        {
            while (values.Count > max) values.RemoveAt(0);
        }

        private static bool ReadExact(Stream s, byte[] buffer, int len)
        {
            int off = 0;
            while (off < len)
            {
                int n = s.Read(buffer, off, len - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        private static byte[] ToBE(byte[] src, int offset, int count)
        {
            var tmp = new byte[count];
            Buffer.BlockCopy(src, offset, tmp, 0, count);
            Array.Reverse(tmp);
            return tmp;
        }

        private static BitmapImage JpegToBitmapImage(byte[] jpeg)
        {
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(jpeg);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
    }
}

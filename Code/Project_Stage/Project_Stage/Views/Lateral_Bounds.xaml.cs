
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;
using System.Globalization;
using Project_Stage.DataSet;
using Project_Stage.Models;
using System.Speech.Synthesis;

namespace Project_Stage.Views
{
    public partial class Lateral_Bounds : Window
    {
        private Process pythonProcess;
        private CancellationTokenSource streamCts;
        private Task streamTask;

        private const string Host = "127.0.0.1";
        private const int Port = 5051;
        private const int CtrlPort = 5052;

        private LineSeries lateralSeries;
        private LineSeries flightSeries;
        private LineSeries gctSeries;

        private const int MaxRepsPoints = 300;
        private int? _lastPlottedLandingF = null;

        private readonly TrainingContext _db;
        private readonly Coach _coach;

        private bool _running = false;

        private MetricsPayload _lastPayload;
        private int _lastLeft = 0, _lastRight = 0;

        private DateTime _sessionStart;
        private string _sessionSource = "";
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


        public Lateral_Bounds()
        {
            InitializeComponent();
            InitializeCharts();
            synthesizer.SelectVoice("Microsoft David Desktop");
            synthesizer.Rate = 2;
            synthesizer.Volume = 100;
            SetRunning(false);
        }

        public Lateral_Bounds(TrainingContext db, Coach coach) : this()
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _coach = coach ?? throw new ArgumentNullException(nameof(coach));
        }

        private void InitializeCharts()
        {
            lateralSeries = new LineSeries { Title = "Lateral (cm)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            lateralChart.Series = new SeriesCollection { lateralSeries };

            flightSeries = new LineSeries { Title = "Flight (ms)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            flightChart.Series = new SeriesCollection { flightSeries };

            gctSeries = new LineSeries { Title = "GCT (ms)", Values = new ChartValues<double>(), PointGeometry = DefaultGeometries.Circle, PointGeometrySize = 6 };
            gctChart.Series = new SeriesCollection { gctSeries };
        }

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

        private async void LoadVideo_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog { Filter = "Video files (*.mp4;*.avi;*.mov;*.mkv)|*.mp4;*.avi;*.mov;*.mkv" };
            if (ofd.ShowDialog() != true) return;

            if (await StartPythonAsync(ofd.FileName))
            {
                StartClientReader();
                SetRunning(true);
            }
        }

        private async void AnalyzeButton_Click(object sender, RoutedEventArgs e)
        {
            if (await StartPythonAsync("0"))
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

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            SaveButton.IsEnabled = false;
            try
            {
                if (_db == null || _coach == null)
                {
                    MessageBox.Show("DB or coach not set.");
                    return;
                }

                var picker = new PlayerPickerDialog(_db, _coach, "Lateral Bounds") { Owner = this };
                if (picker.ShowDialog() != true || picker.SelectedPlayer == null)
                {
                    SaveButton.IsEnabled = _running;
                    return;
                }

                var selectedPlayer = picker.SelectedPlayer;

                await StopGracefullyAsync();
                await SaveToDatabaseAsync(selectedPlayer);

                MessageBox.Show($"Saved to database.", "Session saved", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Save failed:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                ResetUi();
                SetRunning(false);
            }
        }

        private async Task<bool> StartPythonAsync(string sourceArg)
        {
            StopPython();

            string pythonPath = @"C:\anaconda\envs\plyometric-env\python.exe";
            string scriptPath = @"C:\Users\hp\Desktop\Projet Stage UXVCenter\AI-based-Analysis-of-Plyometric-Training-in-Football\Code\Project_Stage\Project_Stage\PythonScripts\lateral_bounds_stream.py";

            if (!File.Exists(pythonPath)) { MessageBox.Show("Python not found:\n" + pythonPath); return false; }
            if (!File.Exists(scriptPath)) { MessageBox.Show("Script not found:\n" + scriptPath); return false; }

            var psi = new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = $"\"{scriptPath}\" \"{sourceArg}\" {Port}",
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
                MessageBox.Show("Failed to start Python:\n" + ex.Message);
                return false;
            }

            await Task.Delay(300);

            _lastPlottedLandingF = null;
            lateralSeries.Values.Clear();
            flightSeries.Values.Clear();
            gctSeries.Values.Clear();
            _lastPayload = null;
            _lastLeft = _lastRight = 0;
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
                        MessageBox.Show("Could not connect to Python stream: " + (lastEx?.Message ?? ""));
                        SetRunning(false);
                    });
                    return;
                }

                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    var header = new byte[24];

                    while (!token.IsCancellationRequested)
                    {
                        if (!ReadExact(ns, header, header.Length)) break;

                        ulong frameIdx = BitConverter.ToUInt64(ToBE(header, 0, 8), 0);
                        int left = BitConverter.ToInt32(ToBE(header, 8, 4), 0);
                        int right = BitConverter.ToInt32(ToBE(header, 12, 4), 0);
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
                            payload = JsonSerializer.Deserialize<MetricsPayload>(jsonBuf, opts);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine("JSON parse error: " + ex.Message);
                        }

                        Dispatcher.Invoke(() =>
                        {
                            videoImage.Source = bmp;
                            LeftJumpBox.Text = left.ToString();
                            RightJumpBox.Text = right.ToString();
                            _lastLeft = left; _lastRight = right;

                            if (payload?.avg != null)
                            {
                                AvgLatText.Text = payload.avg.lat_cm.ToString("0.0");
                                AvgHgtText.Text = payload.avg.hgt_cm.ToString("0.0");
                                AvgFltText.Text = payload.avg.flt_ms.ToString("0");
                                AvgGctText.Text = payload.avg.gct_ms.ToString("0");
                            }
                            var lat = TryGetDouble(payload.last, "lateral_cm");
                            var flt = TryGetDouble(payload.last, "flight_ms");
                            var gct = TryGetDouble(payload.last, "gct_ms");  // usually null for "last"

                            if (payload != null && payload.last.ValueKind == JsonValueKind.Object)
                            {
                                int? landingF = TryGetInt(payload.last, "landing_f");
                                if (landingF.HasValue && landingF != _lastPlottedLandingF)
                                {
                                    
                                    if (lat.HasValue) lateralSeries.Values.Add(lat.Value);
                                    if (flt.HasValue) flightSeries.Values.Add(flt.Value);
                                    if (gct.HasValue) gctSeries.Values.Add(gct.Value);

                                    _lastPlottedLandingF = landingF;

                                    Trim(lateralSeries.Values, MaxRepsPoints);
                                    Trim(flightSeries.Values, MaxRepsPoints);
                                    Trim(gctSeries.Values, MaxRepsPoints);
                                }
                            }

                            // plot GCT when Python tells us it's known (at next takeoff)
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

                            int repId = 0;
                            if (payload?.last.ValueKind == JsonValueKind.Object)
                            {
                                repId = TryGetInt(payload.last, "landing_f") ?? _lastPlottedLandingF ?? -1;
                            }

                            var newMsg = UpdateFeedback(repId, lat, flt, gct);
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

        private bool _startMessageShown = false; // new flag

        private string UpdateFeedback(int repId, double? lateral, double? flight, double? gct)
        {
            // Only give feedback once per rep
            if (repId == _lastRepId)
                return null;

            _lastRepId = repId;

            // --- START SESSION FEEDBACK ---
            if (!_sessionStarted)
            {
                if (!_startMessageShown && (!lateral.HasValue || !flight.HasValue || !gct.HasValue))
                {
                    string readyMsg = "Prepare yourself!";
                    FeedbackText.Foreground = severityColors[Severity.Info];
                    SpeakFeedback(readyMsg, Severity.Info);
                    _startMessageShown = true;
                    return readyMsg;
                }
                else if (lateral.HasValue && flight.HasValue && gct.HasValue)
                {
                    // First valid rep → session officially started
                    _sessionStarted = true;
                }
            }

            // --- FEEDBACK FOR THIS REP ---
            string message = null;
            Severity severity = Severity.Info;

            // GCT feedback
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

            // Flight feedback
            if (string.IsNullOrEmpty(message) && flight.HasValue)
            {
                if (flight.Value < 250)
                {
                    message = PickRandomDifferent(_lastMessage, "Jump higher!", "Give me more height!", "Explode upwards!");
                    severity = Severity.Critical;
                }
                else if (flight.Value >= 400)
                {
                    message = PickRandomDifferent(_lastMessage, "Fly higher!", "Great air time!", "Excellent jump!");
                    severity = Severity.Coach;
                }
            }

            // Lateral feedback
            if (string.IsNullOrEmpty(message) && lateral.HasValue)
            {
                if (lateral.Value < 50)
                {
                    message = PickRandomDifferent(_lastMessage, "Push sideways!", "Extend more laterally!", "More side power!");
                    severity = Severity.Critical;
                }
                else if (lateral.Value >= 100)
                {
                    message = PickRandomDifferent(_lastMessage, "Great reach!", "Strong lateral push!", "Awesome distance!");
                    severity = Severity.Coach;
                }
            }

            // Default motivational message
            if (string.IsNullOrEmpty(message))
            {
                message = PickRandomDifferent(_lastMessage, "Solid jump, keep going!", "Nice form, stay sharp!", "Looking good, continue!");
                severity = Severity.Info;
            }

            _lastMessage = message;

            FeedbackText.Foreground = severityColors[severity];
            SpeakFeedback(message, severity);

            return message;
        }

        private void FullFeedbackBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_lastPayload == null || lateralSeries.Values.Count == 0)
            {
                MessageBox.Show("No data yet. Perform some reps first!", "Info", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Extract data
            var lateral = lateralSeries.Values.Cast<double>().ToArray();
            var flight = flightSeries.Values.Cast<double>().ToArray();
            var gct = gctSeries.Values.Cast<double>().ToArray();

            // Averages
            double avgLat = lateral.Average();
            double avgFlight = flight.Average();
            double avgGCT = gct.Average();

            // Extremes
            double maxLat = lateral.Max(), minLat = lateral.Min();
            double maxFlight = flight.Max(), minFlight = flight.Min();
            double minGCT = gct.Min(), maxGCT = gct.Max();

            // Rep indices (1-based)
            int bestLatRep = Array.IndexOf(lateral, maxLat) + 1;
            int bestFlightRep = Array.IndexOf(flight, maxFlight) + 1;
            int fastestGCTRep = Array.IndexOf(gct, minGCT) + 1;

            int worstLatRep = Array.IndexOf(lateral, minLat) + 1;
            int worstFlightRep = Array.IndexOf(flight, minFlight) + 1;
            int slowestGCTRep = Array.IndexOf(gct, maxGCT) + 1;

            // --- Strengths ---
            var strengths = new List<string>();

            if (avgLat >= 90)
                strengths.Add($"✅ Your average lateral bound reached {avgLat:F1} cm — excellent side-to-side power and coordination. Rep #{bestLatRep} showed peak force and control.");

            if (avgFlight >= 400)
                strengths.Add($"✅ Flight time averaged {avgFlight:F1} ms, with your longest airtime on rep #{bestFlightRep}. That reflects strong takeoff velocity and mid-air stability.");

            if (avgGCT <= 400)
                strengths.Add($"✅ Ground contact time averaged {avgGCT:F1} ms — impressively quick. Rep #{fastestGCTRep} showed elite-level reactive strength and SSC efficiency.");

            if (!strengths.Any())
                strengths.Add("✅ You maintained consistent effort across all reps — a sign of discipline and neuromuscular control. That’s a solid foundation to build on!");

            // --- Weaknesses ---
            var weaknesses = new List<string>();

            if (minLat < 75)
                weaknesses.Add($"⚠️ Your shortest lateral bound was {minLat:F1} cm on rep #{worstLatRep}. This may indicate reduced lateral force production or imbalance in push-off mechanics.");

            if (minFlight < 320)
                weaknesses.Add($"⚠️ Flight time dropped to {minFlight:F1} ms on rep #{worstFlightRep}, suggesting limited vertical impulse or hesitation during takeoff.");

            if (maxGCT > 480)
                weaknesses.Add($"⚠️ Ground contact time peaked at {maxGCT:F1} ms on rep #{slowestGCTRep}. That reflects delayed rebound and inefficient stretch-shortening cycle usage.");

            if (!weaknesses.Any())
                weaknesses.Add("⚠️ No major weaknesses detected — your performance is steady and well-balanced. Great job staying consistent!");

            // --- Precision Advice ---
            var advice = new List<string>();

            if (avgLat < 90)
            {
                advice.Add("🔧 To improve lateral distance, focus on unilateral strength and power. Exercises like lateral sled pushes, single-leg lateral bounds, and resisted skater jumps will help increase horizontal force output.");
                advice.Add("🔧 Also assess symmetry — if one leg consistently underperforms, include single-leg strength work to correct imbalances.");
            }

            if (avgFlight < 400)
            {
                advice.Add("🔧 To boost flight time, train explosive takeoff mechanics. Use band-assisted lateral jumps and depth bounds to increase velocity at push-off.");
                advice.Add("🔧 Emphasize triple extension (hip-knee-ankle) during takeoff — cue full extension and arm drive to maximize airtime.");
            }

            if (avgGCT > 450)
            {
                advice.Add("🔧 To reduce ground contact time, train reactive stiffness. Use low-amplitude pogo hops, lateral drop bounds, and short-contact drills to improve SSC timing.");
                advice.Add("🔧 Focus on landing mechanics — soft knees and quick rebound. Cue 'land and explode' to reinforce fast transitions.");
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
            StopClientReader();
            try
            {
                using var c = new TcpClient();
                c.NoDelay = true;
                await c.ConnectAsync(Host, CtrlPort);
                using var ns = c.GetStream();
                var msg = Encoding.UTF8.GetBytes("STOP\n");
                await ns.WriteAsync(msg, 0, msg.Length);
            }
            catch { }
            await Task.Delay(300);
            StopPython();
        }

        private void StopClientReader()
        {
            try { streamCts?.Cancel(); streamTask?.Wait(300); }
            catch { }
            finally { streamTask = null; streamCts = null; }
        }

        private void StopPython()
        {
            try { if (pythonProcess != null && !pythonProcess.HasExited) pythonProcess.Kill(true); }
            catch { }
            finally { pythonProcess?.Dispose(); pythonProcess = null; }
        }

        private void ResetUi()
        {
            videoImage.Source = null;
            LeftJumpBox.Text = RightJumpBox.Text = "0";
            AvgLatText.Text = AvgHgtText.Text = "0.0";
            AvgFltText.Text = AvgGctText.Text = "0";
            lateralSeries.Values.Clear();
            flightSeries.Values.Clear();
            gctSeries.Values.Clear();
            FeedbackText.Text = "Comments will appear here!";
            FeedbackText.Foreground = Brushes.Gray;
            _lastPlottedLandingF = null;
            _lastPayload = null;
            _lastLeft = _lastRight = 0;
            _sessionSource = "";
        }

        protected override void OnClosed(EventArgs e)
        {
            StopClientReader();
            StopPython();
            base.OnClosed(e);
        }

        private async Task SaveToDatabaseAsync(Player player)
        {
            if (player == null) throw new ArgumentNullException(nameof(player));

            var session = new Session
            {
                PlayerId = player.PlayerId,
                CoachId = _coach?.CoachId,
                ExerciseName = "Lateral Bounds",
                StartedAtUtc = (_sessionStart == default ? DateTime.UtcNow : _sessionStart.ToUniversalTime()),
                EndedAtUtc = DateTime.UtcNow
            };

            var latArr = lateralSeries.Values.Cast<double>().ToArray();
            var fltArr = flightSeries.Values.Cast<double>().ToArray();
            var gctArr = gctSeries.Values.Cast<double>().ToArray();
            int repsCount = Math.Max(latArr.Length, Math.Max(fltArr.Length, gctArr.Length));

            for (int i = 0; i < repsCount; i++)
            {
                session.Reps.Add(new Rep
                {
                    Index = i + 1,
                    LateralCm = (i < latArr.Length) ? latArr[i] : (double?)null,
                    FlightMs = (i < fltArr.Length) ? fltArr[i] : (double?)null,
                    GctMs = (i < gctArr.Length) ? gctArr[i] : (double?)null,
                    JumpHeightCm = null
                });
            }

            double avgLat = _lastPayload?.avg?.lat_cm ?? (latArr.Length > 0 ? latArr.Average() : 0.0);
            double avgFlt = _lastPayload?.avg?.flt_ms ?? (fltArr.Length > 0 ? fltArr.Average() : 0.0);
            double avgGct = _lastPayload?.avg?.gct_ms ?? (gctArr.Length > 0 ? gctArr.Average() : 0.0);

            session.Summary = new SessionSummary
            {
                TotalReps = repsCount,
                AvgFlightMs = avgFlt,
                AvgGctMs = avgGct,
                AvgJumpHeightCm = null,
                AvgLateralCm = avgLat
            };

            _db.Sessions.Add(session);
            await _db.SaveChangesAsync();
        }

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

        private static void Trim(IChartValues vals, int max) { while (vals.Count > max) vals.RemoveAt(0); }

        private static bool ReadExact(NetworkStream ns, byte[] buffer, int length)
        {
            int read = 0;
            while (read < length)
            {
                int n = ns.Read(buffer, read, length - read);
                if (n == 0) return false;
                read += n;
            }
            return true;
        }

        private static byte[] ToBE(byte[] buf, int offset, int count)
        {
            var tmp = buf.Skip(offset).Take(count).ToArray();
            if (BitConverter.IsLittleEndian) Array.Reverse(tmp);
            return tmp;
        }

        private static BitmapImage JpegToBitmapImage(byte[] jpg)
        {
            using (var ms = new MemoryStream(jpg))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }

        private sealed class MetricsPayload
        {
            public Counts counts { get; set; }
            public Avg avg { get; set; }
            public JsonElement last { get; set; }
            public JsonElement gct_update { get; set; }
            public JsonElement debug { get; set; }
        }

        private sealed class Counts { public int left { get; set; } public int right { get; set; } }
        private sealed class Avg { public double lat_cm { get; set; } public double hgt_cm { get; set; } public double flt_ms { get; set; } public double gct_ms { get; set; } public int reps { get; set; } }
    }
}

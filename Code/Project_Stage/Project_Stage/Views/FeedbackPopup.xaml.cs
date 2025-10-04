using System.Windows;

namespace Project_Stage.Views
{
    public partial class FeedbackPopup : Window
    {
        public FeedbackPopup(string forces, string weaknesses, string advice)
        {
            InitializeComponent();

            ForcesText.Text = forces;
            WeaknessesText.Text = weaknesses;
            AdviceText.Text = advice;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}

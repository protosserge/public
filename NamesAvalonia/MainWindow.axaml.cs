using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Names
{
    public partial class MainWindow : Window
    {
        private readonly NameStore store;

        public MainWindow() : this(new NameStore(NameStore.DefaultPath))
        {
        }

        public MainWindow(NameStore store)
        {
            this.store = store;
            InitializeComponent();

            var names = store.Load(out string? error);
            foreach (string name in names) lstNames.Items.Add(name);
            ShowProblem(error);
        }

        private void ButtonAddName_Click(object? sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(txtName.Text) && !lstNames.Items.Contains(txtName.Text))
            {
                lstNames.Items.Add(txtName.Text);
                txtName.Clear();
                ShowProblem(store.Save(lstNames.Items.OfType<string>()));
            }
        }

        private void ShowProblem(string? text)
        {
            txtProblem.Text = text;
            txtProblem.IsVisible = text != null;
            ToolTip.SetTip(txtProblem, text);
        }
    }
}

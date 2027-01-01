using Avalonia.Controls;
using Avalonia.Input;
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
            string name = txtName.Text?.Trim() ?? "";
            if (name.Length == 0) return;
            if (lstNames.Items.Contains(name))
            {
                ShowProblem($"\"{name}\" is already in the list.");
                return;
            }

            // Insert below the selected row, or at the end if no row is selected.
            int index = lstNames.SelectedIndex < 0 ? lstNames.Items.Count : lstNames.SelectedIndex + 1;
            lstNames.Items.Insert(index, name);
            // Select the new row, so that names added one after another keep their order.
            lstNames.SelectedIndex = index;
            lstNames.ScrollIntoView(index);
            txtName.Clear();
            SaveNames();
        }

        private void ButtonRemoveName_Click(object? sender, RoutedEventArgs e) => RemoveSelectedName();

        private void ListNames_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete) return;
            RemoveSelectedName();
            // The focus was on the removed row: move it to the selected one, so that Delete works again.
            lstNames.UpdateLayout();
            lstNames.ContainerFromIndex(lstNames.SelectedIndex)?.Focus();
            e.Handled = true;
        }

        private void RemoveSelectedName()
        {
            int index = lstNames.SelectedIndex;
            if (index < 0) return;

            lstNames.Items.RemoveAt(index);
            // Select the neighbour, so that several names can be removed in a row.
            lstNames.SelectedIndex = Math.Min(index, lstNames.Items.Count - 1);
            SaveNames();
        }

        private void SaveNames() => ShowProblem(store.Save(lstNames.Items.OfType<string>()));

        private void ShowProblem(string? text)
        {
            txtProblem.Text = text;
            txtProblem.IsVisible = text != null;
            ToolTip.SetTip(txtProblem, text);
        }
    }
}

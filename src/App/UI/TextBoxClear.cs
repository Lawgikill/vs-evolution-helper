using System.Windows.Controls;
using System.Windows.Input;

namespace VSEvolutionHelper.UI
{
    /// <summary>The ✕ that every text box shows while it has text (the TextBox template in Theme.xaml).</summary>
    public static class TextBoxClear
    {
        /// <summary>The ✕ button's command: the parameter is its text box.</summary>
        public static readonly ICommand Command = new RelayCommand(p => Clear(p as TextBox));

        /// <summary>Empties the box and puts the cursor back in it, ready for the next search.</summary>
        internal static void Clear(TextBox box)
        {
            if (box == null) return;
            box.Clear();
            box.Focus();
        }

        /// <summary>
        /// Clears the box if the mouse is over its ✕, and says whether it did. For a box with a suggestions popup:
        /// while a popup that closes on outside clicks is open it holds the mouse, so a click on the ✕ would only
        /// close the popup. Call this from PreviewMouseLeftButtonDown on the popup's parent, which sees that click.
        /// </summary>
        internal static bool ClearIfOver(TextBox box, MouseEventArgs e)
        {
            var button = box?.Template?.FindName("ClearButton", box) as Button;
            if (button == null || !button.IsVisible) return false;
            var p = e.GetPosition(button);
            if (p.X < 0 || p.Y < 0 || p.X >= button.ActualWidth || p.Y >= button.ActualHeight) return false;
            Clear(box);
            return true;
        }
    }
}

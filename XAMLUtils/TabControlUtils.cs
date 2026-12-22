using System.Windows.Controls;

namespace SylverInk.XAMLUtils;

internal static class TabControlUtils
{
    public static void CycleTab(this TabControl control, int delta)
    {
        if (control.Items.Count < 2)
            return;

        control.SelectedIndex += delta;

        if (control.SelectedIndex == control.Items.Count)
            control.SelectedIndex = 0;
        else if (control.SelectedIndex == -1)
            control.SelectedIndex = control.Items.Count - 1;
    }

    public static void PreviewKeyDown(object sender, KeyEventArgs e, ModifierKeys modifiers)
    {
        if (sender is not TabControl control)
            return;

        switch (e.Key)
        {
            case Key.Left when (Keyboard.Modifiers & modifiers) != 0:
                control.CycleTab(-1);
                e.Handled = true;
                break;
            case Key.Right when (Keyboard.Modifiers & modifiers) != 0:
                control.CycleTab(1);
                e.Handled = true;
                break;
        }
    }
}

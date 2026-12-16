using System.Globalization;
using System.Windows.Data;

namespace SylverInk.Mvvm.Converters;

public sealed class FlowDocumentToRichTextBoxConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is FlowDocument docValue)
            return (RichTextBox)docValue.Parent;

        return new RichTextBox();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is RichTextBox boxValue)
            return boxValue.Document;

        return new FlowDocument();
    }
}

public sealed class InverseFlowDocumentToRichTextBoxConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is RichTextBox boxValue)
            return boxValue.Document;

        return new FlowDocument();
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is FlowDocument docValue)
            return (RichTextBox)docValue.Parent;

        return new RichTextBox();
    }
}

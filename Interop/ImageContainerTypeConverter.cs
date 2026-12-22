using System.ComponentModel;
using System.Globalization;

namespace SylverInk.Interop;

internal sealed class ImageContainerTypeConverter : TypeConverter
{
    public override bool CanConvertTo(ITypeDescriptorContext? ctx, Type? dest) => dest == typeof(string) || base.CanConvertTo(ctx, dest);

    public override bool CanConvertFrom(ITypeDescriptorContext? ctx, Type src) => src == typeof(string) || base.CanConvertFrom(ctx, src);

    public override object? ConvertTo(ITypeDescriptorContext? ctx, CultureInfo? culture, object? value, Type dest) => dest == typeof(string) && value is ImageContainer ic ? ic.ToBase64(true) : base.ConvertTo(ctx, culture, value, dest);

    public override object? ConvertFrom(ITypeDescriptorContext? ctx, CultureInfo? culture, object value) => value is string s ? ImageContainer.FromBase64(s) : base.ConvertFrom(ctx, culture, value);
}

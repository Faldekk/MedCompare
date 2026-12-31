using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace MedCompare.Presentation;

/// <summary>Re-renders application diagnostics on a language switch without restarting or repeating an operation.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class UiMessageExtension(string path) : MarkupExtension
{
    public string? Format { get; set; }
    public string? Fallback { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new MultiBinding { Mode = BindingMode.OneWay, Converter = DiagnosticMessageConverter.Instance,
            ConverterParameter = new DiagnosticBindingOptions(Format, Fallback) };
        binding.Bindings.Add(new Binding(path) { Mode = BindingMode.OneWay });
        binding.Bindings.Add(new Binding(nameof(UiLanguage.Language)) { Source = UiLanguage.Current, Mode = BindingMode.OneWay });
        return binding.ProvideValue(serviceProvider);
    }
}

internal sealed record DiagnosticBindingOptions(string? Format, string? Fallback);

internal sealed class DiagnosticMessageConverter : IMultiValueConverter
{
    internal static readonly DiagnosticMessageConverter Instance = new();
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var options = parameter as DiagnosticBindingOptions;
        var value = values.Length == 0 || values[0] == DependencyProperty.UnsetValue ? null : values[0];
        if (value is null) return options?.Fallback is { } fallback ? UiLanguage.Current[fallback] : string.Empty;
        if (options?.Format is { } format)
            return string.Format(CultureInfo.GetCultureInfo(UiLanguage.Current.Language == "en" ? "en-US" : "pl-PL"), UiLanguage.Current[format], value);
        return UiLanguage.Current.TranslateDiagnostic(value.ToString() ?? string.Empty);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException("Diagnostic messages are read-only.");
}

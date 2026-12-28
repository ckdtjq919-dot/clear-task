namespace ClearTask.Windows;

internal sealed class ProcessLanguage(string fallback, Func<string>? provider)
{
    public string Current
    {
        get
        {
            var value = provider?.Invoke();
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
    }
}

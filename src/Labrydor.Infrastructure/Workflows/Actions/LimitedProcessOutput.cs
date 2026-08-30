using System.Text;

namespace Labrydor.Infrastructure.Workflows.Actions;

internal sealed class LimitedProcessOutput
{
    private readonly StringBuilder _builder = new();
    private readonly int _limitChars;
    private readonly object _gate = new();

    public LimitedProcessOutput(int limitChars)
    {
        _limitChars = Math.Max(0, limitChars);
    }

    public bool WasTruncated { get; private set; }

    public void Append(ReadOnlySpan<char> value)
    {
        if (value.Length == 0 || _limitChars == 0)
        {
            WasTruncated |= value.Length > 0;
            return;
        }

        lock (_gate)
        {
            int remaining = _limitChars - _builder.Length;
            if (remaining <= 0)
            {
                WasTruncated = true;
                return;
            }

            int toAppend = Math.Min(remaining, value.Length);
            _builder.Append(value[..toAppend]);
            WasTruncated |= toAppend < value.Length;
        }
    }

    public override string ToString()
    {
        lock (_gate)
        {
            return _builder.ToString();
        }
    }
}

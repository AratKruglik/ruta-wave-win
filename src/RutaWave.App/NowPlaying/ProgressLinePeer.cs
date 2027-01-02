using System.Globalization;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;

namespace RutaWave.App.NowPlaying;

/// <summary>A slider over the seconds of the track, with "0:07 of 3:47" as its text.</summary>
public sealed partial class ProgressLinePeer(ProgressLine owner)
    : FrameworkElementAutomationPeer(owner), IRangeValueProvider, IValueProvider
{
    public bool IsReadOnly => !owner.IsSeekable;

    public double Minimum => 0;

    public double Maximum => Math.Max(owner.Duration, 1);

    public double SmallChange => ProgressLine.StepSeconds;

    public double LargeChange => ProgressLine.StepSeconds;

    double IRangeValueProvider.Value => Math.Clamp(owner.Elapsed, 0, Maximum);

    string IValueProvider.Value => owner.ValueText;

    void IRangeValueProvider.SetValue(double value) => Seek(value);

    void IValueProvider.SetValue(string value) => Seek(double.Parse(value, CultureInfo.CurrentCulture));

    internal void RaiseValueChanged(string before, string after) =>
        RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, after);

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

    protected override string GetClassNameCore() => nameof(ProgressLine);

    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface is PatternInterface.RangeValue or PatternInterface.Value ? this : base.GetPatternCore(patternInterface);

    private void Seek(double seconds)
    {
        if (!owner.IsSeekable)
        {
            throw new ElementNotEnabledException();
        }

        owner.SeekTo(Math.Clamp(seconds, Minimum, Maximum));
    }
}

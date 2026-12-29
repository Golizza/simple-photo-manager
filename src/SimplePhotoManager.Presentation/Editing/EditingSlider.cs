using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// One of the ten adjustment sliders of the editing screen: its label, range, step and current value.
/// </summary>
/// <remarks>
/// The editing view model owns the sliders and is told of every value the user sets. Values set by the view model
/// itself, for example after an undo, are not reported back.
/// </remarks>
public sealed partial class EditingSlider : ObservableObject
{
    private readonly Action<EditingSlider> _changed;
    private readonly int _decimals;
    private readonly bool _signed;
    private bool _silent;

    /// <summary>
    /// Creates a slider.
    /// </summary>
    /// <param name="label">The name shown above the slider.</param>
    /// <param name="minimum">The smallest value.</param>
    /// <param name="maximum">The largest value.</param>
    /// <param name="step">The distance between two values the slider can take.</param>
    /// <param name="decimals">How many decimals the value is shown with.</param>
    /// <param name="signed"><see langword="true"/> to show a plus sign in front of positive values.</param>
    /// <param name="changed">Called when the user sets a new value.</param>
    internal EditingSlider(
        string label, double minimum, double maximum, double step, int decimals, bool signed, Action<EditingSlider> changed)
    {
        Label = label;
        Minimum = minimum;
        Maximum = maximum;
        Step = step;
        _decimals = decimals;
        _signed = signed;
        _changed = changed;
    }

    /// <summary>
    /// Gets the name shown above the slider.
    /// </summary>
    public string Label { get; }

    /// <summary>
    /// Gets the smallest value.
    /// </summary>
    public double Minimum { get; }

    /// <summary>
    /// Gets the largest value.
    /// </summary>
    public double Maximum { get; }

    /// <summary>
    /// Gets the distance between two values the slider can take.
    /// </summary>
    public double Step { get; }

    /// <summary>
    /// Gets the tooltip of the slider, which tells how to bring it back to its default.
    /// </summary>
    public string Hint => Strings.Editing_SliderHint;

    /// <summary>
    /// Gets or sets the value; set by the view when the user moves the slider.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueText))]
    [NotifyPropertyChangedFor(nameof(ResetHint))]
    public partial double Value { get; set; }

    /// <summary>
    /// Gets the tooltip of the reset button next to the value: how to bring the slider back to its default, or that it
    /// is already there.
    /// </summary>
    public string ResetHint => _IsAtDefault() ? Strings.Editing_SliderAtDefault : Strings.Editing_SliderResetTip;

    /// <summary>
    /// Gets the value as shown next to the label, for example "+0,35" or "−20".
    /// </summary>
    public string ValueText
    {
        get
        {
            var rounded = Math.Round(Value, _decimals, MidpointRounding.AwayFromZero);
            var sign = rounded > 0 && _signed ? "+" : rounded < 0 ? "−" : string.Empty;
            var format = _decimals > 0 ? "0." + new string('0', _decimals) : "0";
            return sign + Math.Abs(rounded).ToString(format, CultureInfo.CurrentCulture);
        }
    }

    /// <summary>
    /// Gets the format string of the number box next to the slider, for example "0.00" or "0".
    /// </summary>
    /// <remarks>
    /// There is no plus sign, so the number box can read back the text it shows.
    /// </remarks>
    public string NumberFormat => _decimals > 0 ? "0." + new string('0', _decimals) : "0";

    /// <summary>
    /// Sets the value without reporting it as a change made by the user.
    /// </summary>
    /// <param name="value">The new value.</param>
    internal void SetSilently(double value)
    {
        _silent = true;
        try
        {
            Value = value;
        }
        finally
        {
            _silent = false;
        }
    }

    /// <summary>
    /// Brings the slider back to its default, zero; bound to a double-click on the slider and to the reset button.
    /// </summary>
    [RelayCommand(CanExecute = nameof(_CanReset))]
    private void Reset() => Value = 0;

    /// <summary>
    /// Tells whether the reset button has something to do.
    /// </summary>
    /// <returns><see langword="true"/> when the value, as shown, is not zero.</returns>
    private bool _CanReset() => !_IsAtDefault();

    /// <summary>
    /// Tells whether the value, rounded to the decimals it is shown with, is the default.
    /// </summary>
    /// <returns><see langword="true"/> when the shown value is zero.</returns>
    private bool _IsAtDefault() => Math.Round(Value, _decimals, MidpointRounding.AwayFromZero) == 0;

    /// <summary>
    /// Brings a value into the range and onto the steps of the slider.
    /// </summary>
    /// <param name="value">The value to bring in; not <see cref="double.NaN"/>.</param>
    /// <param name="minimum">The smallest value.</param>
    /// <param name="maximum">The largest value.</param>
    /// <param name="step">The distance between two allowed values.</param>
    /// <param name="decimals">How many decimals are kept, to drop floating-point noise.</param>
    /// <returns>The closest allowed value; halfway between two steps goes away from zero.</returns>
    private static double _Normalize(double value, double minimum, double maximum, double step, int decimals)
    {
        var v = Math.Clamp(value, minimum, maximum);
        if (step > 0)
        {
            v = Math.Round(v / step, MidpointRounding.AwayFromZero) * step;
        }

        return Math.Round(v, decimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Normalizes a new value, updates the reset button and reports a value set by the user to the owner of the slider.
    /// </summary>
    /// <param name="oldValue">The previous value, already normalized.</param>
    /// <param name="newValue">The new value.</param>
    partial void OnValueChanged(double oldValue, double newValue)
    {
        if (double.IsNaN(newValue))
        {
            // A number box left empty or unreadable keeps the old value; putting it back is not a change by the user.
            var silent = _silent;
            _silent = true;
            try
            {
                Value = oldValue;
            }
            finally
            {
                _silent = silent;
            }

            return;
        }

        var normalized = _Normalize(newValue, Minimum, Maximum, Step, _decimals);
        if (!normalized.Equals(newValue))
        {
            // The nested assignment runs this method again with the normalized value, which then reports it once.
            Value = normalized;
            return;
        }

        // Silent values, from another photo, a preset or an undo, move the slider too, so the button must follow.
        ResetCommand.NotifyCanExecuteChanged();
        if (!_silent)
        {
            _changed(this);
        }
    }
}

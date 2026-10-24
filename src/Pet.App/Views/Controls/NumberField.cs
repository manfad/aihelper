using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Pet.App.Views.Controls;

/// <summary>A number on a row: a label, a slider limited to a range and step, and the value with its unit.</summary>
public sealed class NumberField : UserControl
{
    private readonly TextBlock _label = new() { Width = 150, VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _slider = new() { Width = 200, VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = true };
    private readonly TextBlock _value = new() { Margin = new Thickness(8, 0, 0, 0), MinWidth = 60, VerticalAlignment = VerticalAlignment.Center };
    private bool _setting;
    private string _unit = string.Empty;

    /// <summary>Builds the row.</summary>
    public NumberField()
    {
        _slider.ValueChanged += (_, e) =>
        {
            ShowValue();
            if (!_setting)
            {
                ValueChanged?.Invoke(this, e.NewValue);
            }
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(_label);
        row.Children.Add(_slider);
        row.Children.Add(_value);
        Content = row;
    }

    /// <summary>Raised when the user moves the slider (not when <see cref="Value"/> is set from code).</summary>
    public event EventHandler<double>? ValueChanged;

    /// <summary>The label at the start of the row.</summary>
    public string Label
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            AutomationProperties.SetName(_slider, value);
        }
    }

    /// <summary>The unit after the value ("dip"), or empty.</summary>
    public string Unit
    {
        get => _unit;
        set
        {
            _unit = value;
            ShowValue();
        }
    }

    /// <summary>Sets the range and the step of the slider.</summary>
    public void SetRange(double minimum, double maximum, double step)
    {
        _setting = true;
        _slider.Minimum = minimum;
        _slider.Maximum = maximum;
        _slider.TickFrequency = step;
        _slider.SmallChange = step;
        _slider.LargeChange = step * 4;
        _setting = false;
    }

    /// <summary>The value (within the range).</summary>
    public double Value
    {
        get => _slider.Value;
        set
        {
            _setting = true;
            _slider.Value = value;
            _setting = false;
            ShowValue();
        }
    }

    private void ShowValue() =>
        _value.Text = _slider.Value.ToString(_slider.TickFrequency < 1 ? "0.##" : "0", CultureInfo.CurrentCulture) + (_unit.Length > 0 ? $" {_unit}" : string.Empty);
}

using System.ComponentModel;

namespace StreamAudioIsolator.Core;

public sealed class VoiceAppItem : INotifyPropertyChanged
{
    private bool _enabled;

    public VoiceAppItem(string name, bool enabled)
    {
        Name = name;
        _enabled = enabled;
    }

    public string Name { get; }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
            {
                return;
            }

            _enabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
            EnabledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? EnabledChanged;
}

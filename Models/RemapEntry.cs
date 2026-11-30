using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace KeyRemap.Models
{
    public class RemapEntry : INotifyPropertyChanged
    {
        private Key _sourceKey;
        private Key _targetKey;

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Key SourceKey
        {
            get => _sourceKey;
            set
            {
                if (_sourceKey != value)
                {
                    _sourceKey = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(SourceKeyDisplay));
                }
            }
        }

        [JsonConverter(typeof(JsonStringEnumConverter))]
        public Key TargetKey
        {
            get => _targetKey;
            set
            {
                if (_targetKey != value)
                {
                    _targetKey = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TargetKeyDisplay));
                }
            }
        }

        [JsonIgnore]
        public string SourceKeyDisplay => KeyDisplay.Format(SourceKey);
        
        [JsonIgnore]
        public string TargetKeyDisplay => KeyDisplay.Format(TargetKey);

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

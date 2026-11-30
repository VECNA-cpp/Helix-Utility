using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace KeyRemap.Models
{
    public class RemapLayout : INotifyPropertyChanged
    {
        private string _name = "New Layout";
        public string Name
        {
            get => _name;
            set
            {
                if (_name != value)
                {
                    _name = value;
                    OnPropertyChanged();
                }
            }
        }

        private ObservableCollection<RemapEntry> _remaps = new ObservableCollection<RemapEntry>();
        public ObservableCollection<RemapEntry> Remaps
        {
            get => _remaps;
            set
            {
                if (!ReferenceEquals(_remaps, value))
                {
                    _remaps = value ?? new ObservableCollection<RemapEntry>();
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

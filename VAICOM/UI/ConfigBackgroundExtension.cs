using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using VAICOM.Settings;

namespace VAICOM.UI
{
    // Binding source for the background images, so they redraw when the skin changes.
    public sealed class UiSkinSource : INotifyPropertyChanged
    {
        public static UiSkinSource Current { get; } = new UiSkinSource();

        public event PropertyChangedEventHandler PropertyChanged;

        public string Suffix
        {
            get
            {
                if (!string.IsNullOrEmpty(State.ConfigBackgroundVariant))
                {
                    return State.ConfigBackgroundVariant;
                }

                switch (State.activeconfig?.UiSkin)
                {
                    case UiSkin.F15EX: return "_F15EX";
                    case UiSkin.Classic: return "_old";
                    default: return "";
                }
            }
        }

        public void Refresh()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Suffix)));
        }
    }

    public sealed class ConfigBackgroundExtension : MarkupExtension
    {
        public ConfigBackgroundExtension(string name)
        {
            Name = name;
        }

        [ConstructorArgument("name")]
        public string Name { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                throw new InvalidOperationException("A configuration background name is required.");
            }

            var binding = new Binding(nameof(UiSkinSource.Suffix))
            {
                Source = UiSkinSource.Current,
                Mode = BindingMode.OneWay,
                Converter = new BackgroundConverter(Name)
            };
            return binding.ProvideValue(serviceProvider);
        }

        private sealed class BackgroundConverter : IValueConverter
        {
            private readonly string name;

            public BackgroundConverter(string name)
            {
                this.name = name;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                string suffix = value as string ?? "";
                try
                {
                    return Load(name + suffix);
                }
                catch (IOException) when (suffix.Length > 0)
                {
                    // A skin image that was not packaged must not stop the UI from opening.
                    return Load(name);
                }
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return Binding.DoNothing;
            }
        }

        private static BitmapImage Load(string fileSuffix)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri("pack://application:,,,/VAICOMPRO;component/Resources/Images/UI_2511_BG_"
                + fileSuffix + ".png", UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}

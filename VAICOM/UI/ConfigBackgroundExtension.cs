using System;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace VAICOM.UI
{
    [MarkupExtensionReturnType(typeof(BitmapImage))]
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

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri("pack://application:,,,/VAICOMPRO;component/Resources/Images/UI_2511_BG_"
                + Name + State.ConfigBackgroundVariant + ".png", UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
    }
}

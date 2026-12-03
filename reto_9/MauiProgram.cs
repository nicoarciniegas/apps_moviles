using Microsoft.Extensions.Logging;

namespace Reto9
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

#if ANDROID
            Microsoft.Maui.Handlers.WebViewHandler.Mapper.AppendToMapping("AndroidSettings", (handler, view) =>
            {
                var s = handler.PlatformView.Settings;
                s.JavaScriptEnabled = true;
                s.DomStorageEnabled = true;
                s.MixedContentMode = Android.Webkit.MixedContentHandling.AlwaysAllow;
            });
#endif


#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}

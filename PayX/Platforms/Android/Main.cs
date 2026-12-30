using Android.App;
using Android.Runtime;
namespace PayX;
[Activity(Theme="@style/Maui.SplashTheme", MainLauncher=true)]
public class MainActivity : MauiAppCompatActivity { }
[Application]
public class MainApplication(IntPtr h, JniHandleOwnership o) : MauiApplication(h, o)
{
    protected override MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<App>().Build();
}

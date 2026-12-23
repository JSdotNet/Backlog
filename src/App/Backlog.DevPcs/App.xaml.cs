namespace Backlog.DevPcs;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    /// <summary>The app's one window, titled as the app is named.</summary>
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new MainPage()) { Title = "Dev PCs" };
}

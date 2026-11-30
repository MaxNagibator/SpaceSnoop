namespace SpaceSnoop.Wpf.Bootstrap.Platform;

public static class AdminRestart
{
    public static bool Run(IApplicationLifetime lifetime)
    {
        if (!AdminElevation.TryRestartAsAdmin())
        {
            return false;
        }

        App.SkipUpdateOnExit();
        lifetime.Shutdown();
        return true;
    }
}

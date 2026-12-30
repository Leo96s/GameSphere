namespace GameSphere_desktop.Startup;

public enum AutostartState
{
    Off,
    On,
    /// <summary>Turned off in the system, such as in the Task Manager. The app does not turn it back on by itself.</summary>
    TurnedOffOutside,
    /// <summary>Only the installed app opens with the system.</summary>
    NotInstalled,
    /// <summary>The app was opened with another data folder.</summary>
    OtherDataFolder,
}

/// <summary>Opening with the system. What it says is what the system has, never a copy of it.</summary>
/// <remarks>Its methods throw <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.</remarks>
public interface IAutostart
{
    AutostartState Read();

    /// <summary>Only because the person asked.</summary>
    void TurnOn();

    void TurnOff();

    /// <summary>When it is on and the app moved, points it at the app again. Changes nothing otherwise.</summary>
    void Repair();
}

/// <summary>For the copies that cannot open with the system.</summary>
public sealed class NoAutostart(AutostartState why) : IAutostart
{
    public AutostartState Read() => why;

    public void TurnOn()
    {
    }

    public void TurnOff()
    {
    }

    public void Repair()
    {
    }
}

using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

public sealed class RunningProgramsTests
{
    [Fact]
    public void Programs_of_other_people_are_left_out_without_exceptions()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux reads /proc.");
        var thread = Environment.CurrentManagedThreadId;
        var thrown = 0;
        void Count(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == thread && e.Exception is UnauthorizedAccessException)
            {
                thrown++;
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += Count;
        IReadOnlyList<RunningProgram> programs;
        try
        {
            programs = new SystemPrograms().Current();
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }

        var own = Assert.Single(programs, program => program.Id == Environment.ProcessId);
        Assert.Equal(Environment.ProcessPath, own.Path);
        // Only the refusals count: a program that ends in the middle of being read can give another one.
        Assert.Equal(0, thrown);
    }
}

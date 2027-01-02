using System.Reflection;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Everything asked of the site or of the system counts as being done until it ends, also what is still to be written.</summary>
public sealed class CountedWorkTests
{
    [Fact]
    public void Every_call_to_the_server_and_its_parts_is_counted()
    {
        var busy = new WorkInProgress();
        var fake = Fake.Of<IServerLink>();

        Check(typeof(IServerLink), busy.Watch((IServerLink)fake), () => busy.IsExchanging);
    }

    [Fact]
    public void Every_call_to_the_desktop_is_counted()
    {
        var busy = new WorkInProgress();

        Check(typeof(IDesktop), busy.Watch((IDesktop)Fake.Of<IDesktop>()), () => busy.IsInWindow);
    }

    private static void Check(Type contract, object watched, Func<bool> isBusy)
    {
        var seen = 0;
        foreach (var method in contract.GetInterfaces().Prepend(contract).SelectMany(type => type.GetMethods()))
        {
            var arguments = method.GetParameters()
                .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                .ToArray();
            if (typeof(Task).IsAssignableFrom(method.ReturnType))
            {
                Fake.Pending = null;
                var task = (Task)method.Invoke(watched, arguments)!;
                Assert.True(isBusy(), $"{contract.Name}.{method.Name} is not counted.");
                Fake.Pending!();
                Assert.True(task.IsCompletedSuccessfully);
                Assert.False(isBusy(), $"{contract.Name}.{method.Name} never ends.");
                seen++;
            }
            else if (method.ReturnType.IsInterface && method.ReturnType.Assembly == typeof(IServerLink).Assembly)
            {
                Check(method.ReturnType, method.Invoke(watched, arguments)!, isBusy);
            }
        }

        Assert.True(seen > 0 || contract == typeof(IServerLink), $"{contract.Name} has nothing to count.");
    }

    /// <summary>Any of the interfaces, whose tasks only end when told.</summary>
    public class Fake : DispatchProxy
    {
        [ThreadStatic]
        private static Action? _pending;

        public static Action? Pending
        {
            get => _pending;
            set => _pending = value;
        }

        public static object Of<T>() => Create<T, Fake>()!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var type = targetMethod!.ReturnType;
            if (type.IsInterface && type.Assembly == typeof(IServerLink).Assembly)
            {
                return typeof(Fake).GetMethod(nameof(Of))!.MakeGenericMethod(type).Invoke(null, null);
            }

            if (!typeof(Task).IsAssignableFrom(type))
            {
                return null;
            }

            var result = type.IsGenericType ? type.GetGenericArguments()[0] : typeof(bool);
            var source = Activator.CreateInstance(typeof(TaskCompletionSource<>).MakeGenericType(result))!;
            Pending = () => source.GetType().GetMethod("SetResult")!.Invoke(source, [result.IsValueType ? Activator.CreateInstance(result) : null]);
            return source.GetType().GetProperty("Task")!.GetValue(source);
        }
    }
}

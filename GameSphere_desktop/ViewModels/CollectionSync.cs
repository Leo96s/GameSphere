using System.Collections.ObjectModel;

namespace GameSphere_desktop.ViewModels;

internal static class CollectionSync
{
    /// <summary>Makes the collection equal to the list, touching only what is different, so that the window does not lose its place.</summary>
    public static void SyncTo<T>(this ObservableCollection<T> collection, IReadOnlyList<T> wanted)
        where T : class
    {
        var kept = wanted.ToHashSet();
        for (var i = collection.Count - 1; i >= 0; i--)
        {
            if (!kept.Contains(collection[i]))
            {
                collection.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < collection.Count && ReferenceEquals(collection[i], wanted[i]))
            {
                continue;
            }

            var old = collection.IndexOf(wanted[i]);
            if (old < 0)
            {
                collection.Insert(i, wanted[i]);
            }
            else
            {
                collection.Move(old, i);
            }
        }
    }
}

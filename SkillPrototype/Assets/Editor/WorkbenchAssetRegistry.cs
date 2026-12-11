using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BladeLab.Editor
{
    public enum WorkbenchAssetDestination { Action, Timeline, Viewport, Socket, Character }

    public readonly struct WorkbenchAssetDrop
    {
        public readonly WorkbenchAssetDestination Destination;
        public readonly VisualSocket Socket;
        public readonly float Time;
        public readonly bool Timed;
        public readonly string ActionId;

        internal WorkbenchAssetDrop(WorkbenchAssetDestination destination, VisualSocket socket, float time, bool timed, string action)
        {
            Destination = destination; Socket = socket; Time = time; Timed = timed; ActionId = action;
        }
    }

    public sealed class WorkbenchAssetAddContext
    {
        private readonly Action<Object, VisualSocket, float, bool> addBuiltIn;
        public WorkbenchAssetDrop Drop { get; }

        internal WorkbenchAssetAddContext(WorkbenchAssetDrop drop, Action<Object, VisualSocket, float, bool> addBuiltIn)
        {
            Drop = drop;
            this.addBuiltIn = addBuiltIn;
        }

        public void AddBuiltIn(Object asset) => addBuiltIn(asset, Drop.Socket, Drop.Time, Drop.Timed);

        public void AddBuiltIn(Object asset, VisualSocket socket, float time, bool timed)
            => addBuiltIn(asset, socket, time, timed);
    }

    public static class WorkbenchAssetRegistry
    {
        internal sealed class Entry
        {
            internal Type Type;
            internal string Category, Label;
            internal Func<Object, WorkbenchAssetDrop, bool> CanDrop;
            internal Action<Object, WorkbenchAssetAddContext> Add;
            internal Action<Object, Rect> Preview;
        }

        private static readonly Dictionary<Type, Entry> entries = new Dictionary<Type, Entry>();
        internal static int Version { get; private set; }
        internal static IEnumerable<Entry> Entries => entries.Values;

        // Register from an Editor InitializeOnLoad method. Category IDs are persisted in workbench state.
        public static void Register<T>(string categoryId, string categoryLabel,
            Action<T, WorkbenchAssetAddContext> add = null, Func<T, WorkbenchAssetDrop, bool> canDrop = null,
            Action<T, Rect> preview = null) where T : ScriptableObject
        {
            if (string.IsNullOrWhiteSpace(categoryId)) throw new ArgumentException("A category ID is required.", nameof(categoryId));
            if (string.IsNullOrWhiteSpace(categoryLabel)) throw new ArgumentException("A category label is required.", nameof(categoryLabel));
            if (entries.Values.Any(entry => entry.Type != typeof(T) && entry.Category == categoryId && entry.Label != categoryLabel))
                throw new ArgumentException("Registrations in one category must use the same label.", nameof(categoryLabel));
            entries[typeof(T)] = new Entry
            {
                Type = typeof(T), Category = categoryId, Label = categoryLabel,
                Add = add == null ? null : (asset, context) => add((T)asset, context),
                CanDrop = canDrop == null ? null : (asset, context) => canDrop((T)asset, context),
                Preview = preview == null ? null : (asset, rect) => preview((T)asset, rect)
            };
            Version++;
        }

        public static void Unregister<T>() where T : ScriptableObject
        {
            if (entries.Remove(typeof(T))) Version++;
        }

        internal static Entry Find(Object asset) => asset && entries.TryGetValue(asset.GetType(), out var entry) ? entry : null;
    }
}

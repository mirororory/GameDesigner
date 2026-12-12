using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BladeLab.Editor
{
    [FilePath("UserSettings/BladeLabSandbox.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class WorkbenchSandbox : ScriptableSingleton<WorkbenchSandbox>
    {
        internal enum Shape { Block, Ball, Cylinder, Model }

        [Serializable]
        internal sealed class Item
        {
            public Shape Shape;
            public VisualAttachment Visual;
            public bool Hidden;

            public Item(Shape shape, string name, Vector3 position, Vector3 scale, GameObject model = null)
            {
                Shape = shape;
                Visual = new VisualAttachment
                {
                    Name = name, Position = position, Scale = scale, Model = model, Socket = VisualSocket.Ground
                };
            }
        }

        [SerializeField] internal List<Item> items = new List<Item>
        {
            new Item(Shape.Block, "测试台", new Vector3(0, .12f, 0), new Vector3(3.8f, .24f, 2.6f)),
            new Item(Shape.Cylinder, "圆柱", new Vector3(-1, .84f, 0), new Vector3(.84f, 1.2f, .84f)),
            new Item(Shape.Ball, "球体", new Vector3(.15f, .78f, 0), Vector3.one * 1.08f),
            new Item(Shape.Block, "方块", new Vector3(1.18f, .59f, 0), Vector3.one * .7f)
        };

        internal void RecordChange() => Undo.RecordObject(this, "调整测试区对象");
        internal void Persist() => Save(true);
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;

namespace BladeLab.Editor
{
    public static class MagicExamples
    {
        public const string Folder="Assets/Settings/Magic";
        public static string Ensure(string type)
        {
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Settings","Magic");
            if(!AssetDatabase.IsValidFolder(Folder+"/"+type))AssetDatabase.CreateFolder(Folder,type);
            return Folder+"/"+type+"/";
        }

        // A restore point for the shipped workbench documents. Never resave live assets from defaults.
        [Serializable] sealed class Samples { public Entry[] Items=Array.Empty<Entry>(); }
        [Serializable] sealed class Entry { public string Path="",Guid="",Asset="",Meta=""; }

        static Samples Load()
        {
            using var stream=File.OpenRead("Assets/Editor/MagicSamples.json.gz.bytes");
            using var gzip=new GZipStream(stream,CompressionMode.Decompress);
            using var reader=new StreamReader(gzip,Encoding.UTF8);
            return JsonUtility.FromJson<Samples>(reader.ReadToEnd());
        }

        static void WriteNew(string path,string content)
        {
            using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
            using var writer=new StreamWriter(file,new UTF8Encoding(false));
            writer.Write(content);
        }

        [MenuItem("Blade Lab/示例/创建魔法阵与法术示例")]
        public static void Create()
        {
            int added=0;
            var samples=Load();
            foreach(var item in samples.Items)
            {
                if(!Regex.IsMatch(item.Path,@"^(Magic|Staff|SpellLab)/[a-zA-Z0-9_]+/[\w ·]+\.asset$") ||
                    !Regex.IsMatch(item.Guid,"^[a-f0-9]{32}$") || !item.Meta.Contains("guid: "+item.Guid))
                    throw new InvalidDataException("示例路径或标识无效 "+item.Path);
                string path="Assets/Settings/"+item.Path;
                // Unity can remember a removed GUID until the editor restarts.
                if(File.Exists(path) || File.Exists(AssetDatabase.GUIDToAssetPath(item.Guid)))continue;
                string meta=path+".meta";
                if(File.Exists(meta) && !File.ReadAllText(meta).Contains("guid: "+item.Guid))continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if(!File.Exists(meta))WriteNew(meta,item.Meta);
                WriteNew(path,item.Asset);
                added++;
            }
            if(added>0)AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"已检查 {samples.Items.Length} 项魔法示例，补齐 {added} 项，保留现有资产。");
        }
    }
}

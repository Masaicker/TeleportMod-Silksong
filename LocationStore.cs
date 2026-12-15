using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class TeleportMod
{
    // 与 1.2 共用同一组序列化类型，不迁移文件。
    // 全局序号计数器（持续递增，不重复使用）
    private static int nextSerialNumber = 1;
    // 存档数据结构
    public struct SaveSlot
    {
        public Vector3 position;
        public string scene;
        public bool hasData;
        public DateTime saveTime;

        public SaveSlot(Vector3 pos, string sceneName)
        {
            position = pos;
            scene = sceneName;
            hasData = true;
            saveTime = DateTime.Now;
        }

        public SaveSlot(Vector3 pos, string sceneName, DateTime time)
        {
            position = pos;
            scene = sceneName;
            hasData = true;
            saveTime = time;
        }
    }

    // 扩展存档数据结构 - 支持更多信息
    public class ExtendedSaveSlot
    {
        public Vector3 position;
        public string scene = "";
        public DateTime saveTime;
        public string displayName = "";
        public bool hasData = false;
        public string customNote = "";
        public int serialNumber = 0;  // 序号（用于UI显示排序）

        public ExtendedSaveSlot() { }
        internal ExtendedSaveSlot Copy() => (ExtendedSaveSlot)MemberwiseClone();

        public ExtendedSaveSlot(Vector3 pos, string sceneName, string? name = null, string? note = null, bool assignNewSerial = true)
        {
            position = pos;
            scene = sceneName ?? "";
            saveTime = DateTime.Now;
            // 使用场景名+时间戳作为默认名称（只显示时间，不显示日期）
            displayName = name ?? $"{sceneName} {saveTime:HH:mm}";
            customNote = note ?? "";
            hasData = true;
            // 只在需要时分配新序号（新建存档），覆盖时不分配
            serialNumber = assignNewSerial ? checked(nextSerialNumber++) : 0;
        }

        public ExtendedSaveSlot(SaveSlot oldSlot)
        {
            position = oldSlot.position;
            scene = oldSlot.scene ?? "";
            saveTime = oldSlot.saveTime;  // 保持原始时间戳，不重新设置
            // 传统存档使用简单的Legacy标识，具体名称在GetAllSaveSlots中设置
            displayName = $"Legacy Save {saveTime:HH:mm}";
            customNote = "";
            hasData = oldSlot.hasData;
        }
    }

    // 可序列化的存档数据
    [System.Serializable]
    public class PersistentData
    {
        public Dictionary<int, SerializableSaveSlot> saveSlots = new Dictionary<int, SerializableSaveSlot>();
        public Dictionary<string, SerializableExtendedSaveSlot> extendedSlots = new Dictionary<string, SerializableExtendedSaveSlot>();
        public int nextSerialNumber = 1;  // 序号计数器
    }

    [System.Serializable]
    public class SerializableSaveSlot
    {
        public float x, y, z;
        public string scene = "";
        public bool hasData = false;
        public string saveTimeString = "";

        public SerializableSaveSlot() { }

        public SerializableSaveSlot(SaveSlot slot)
        {
            x = slot.position.x;
            y = slot.position.y;
            z = slot.position.z;
            scene = slot.scene ?? "";
            hasData = slot.hasData;
            saveTimeString = slot.saveTime.ToString("yyyy-MM-dd HH:mm:ss");
        }

        public SaveSlot ToSaveSlot()
        {
            // 解析保存时间
            DateTime saveTime;
            if (DateTime.TryParse(saveTimeString, out saveTime))
            {
                return new SaveSlot(new Vector3(x, y, z), scene, saveTime);
            }
            else
            {
                // 如果解析失败，使用默认时间
                return new SaveSlot(new Vector3(x, y, z), scene);
            }
        }
    }

    [System.Serializable]
    public class SerializableExtendedSaveSlot
    {
        public float x, y, z;
        public string scene = "";
        public string saveTimeString = "";
        public string displayName = "";
        public bool hasData = false;
        public string customNote = "";
        public int serialNumber = 0;  // 序号

        public SerializableExtendedSaveSlot() { }

        public SerializableExtendedSaveSlot(ExtendedSaveSlot slot)
        {
            x = slot.position.x;
            y = slot.position.y;
            z = slot.position.z;
            scene = slot.scene ?? "";
            saveTimeString = slot.saveTime.ToString("yyyy-MM-dd HH:mm:ss");
            displayName = slot.displayName ?? "";
            customNote = slot.customNote ?? "";
            hasData = slot.hasData;
            serialNumber = slot.serialNumber;
        }

        public ExtendedSaveSlot ToExtendedSaveSlot()
        {
            var slot = new ExtendedSaveSlot();
            slot.position = new Vector3(x, y, z);
            slot.scene = scene ?? "";
            slot.displayName = displayName ?? "";
            slot.customNote = customNote ?? "";
            slot.hasData = hasData;
            slot.serialNumber = serialNumber;

            // 解析保存时间
            if (DateTime.TryParse(saveTimeString, out DateTime parsedTime))
            {
                slot.saveTime = parsedTime;
            }
            else
            {
                slot.saveTime = DateTime.Now;
            }

            return slot;
        }
    }

    internal sealed class LocationStore
    {
        private readonly string path;
        internal Dictionary<int, SaveSlot> Quick { get; private set; } = new Dictionary<int, SaveSlot>();
        internal Dictionary<string, ExtendedSaveSlot> Manual { get; private set; } = new Dictionary<string, ExtendedSaveSlot>();
        internal bool ReadOnly { get; private set; }
        internal int Count => Quick.Count + Manual.Count;

        internal LocationStore(string path) => this.path = path;

        internal void Load(Action<string> warn)
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
            try { Read(path); }
            catch (Exception ex)
            {
                ReadOnly = true;
                warn($"坐标读取失败，进入只读模式 | Read-only: {ex.Message}");
                try { Read(path + ".bak"); }
                catch (Exception backup) { warn($"备份不可用 | Backup unavailable: {backup.Message}"); }
            }
        }

        private static void Validate(string scene, Vector3 position)
        {
            if (string.IsNullOrWhiteSpace(scene) || !float.IsFinite(position.x) ||
                !float.IsFinite(position.y) || !float.IsFinite(position.z))
                throw new InvalidDataException("Invalid teleport location");
        }

        private void Read(string file)
        {
            var json = JObject.Parse(File.ReadAllText(file),
                new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (!(json["saveSlots"] is JObject) && !(json["extendedSlots"] is JObject))
                throw new InvalidDataException("Unknown location format");
            foreach (var collection in new[] { json["saveSlots"], json["extendedSlots"] })
            {
                if (collection == null) continue;
                if (!(collection is JObject slots)) throw new InvalidDataException("Invalid location list");
                foreach (var pair in slots)
                {
                    if (!(pair.Value is JObject item) || item["hasData"]?.Type != JTokenType.Boolean ||
                        (item.Value<bool>("hasData") && (item["x"] == null || item["y"] == null)))
                        throw new InvalidDataException("Incomplete location: " + pair.Key);
                }
            }
            var data = json.ToObject<PersistentData>() ?? throw new InvalidDataException();
            var quick = new Dictionary<int, SaveSlot>();
            var manual = new Dictionary<string, ExtendedSaveSlot>();
            foreach (var item in data.saveSlots)
            {
                if (!item.Value.hasData) continue;
                var slot = item.Value.ToSaveSlot();
                Validate(slot.scene, slot.position);
                quick.Add(item.Key, slot);
            }
            foreach (var item in data.extendedSlots)
            {
                if (!item.Value.hasData) continue;
                var slot = item.Value.ToExtendedSaveSlot();
                Validate(slot.scene, slot.position);
                manual.Add(item.Key, slot);
            }
            int max = manual.Values.Select(s => s.serialNumber).DefaultIfEmpty().Max();
            int next = Math.Max(Math.Max(1, data.nextSerialNumber), checked(max + 1));
            foreach (var slot in manual.Values)
                if (slot.serialNumber <= 0) slot.serialNumber = checked(next++);

            Quick = quick;
            Manual = manual;
            nextSerialNumber = next;
        }

        // 只在副本中替换整条记录，写入失败时原列表和序号均保持不变。
        internal void Commit(Action<Dictionary<int, SaveSlot>, Dictionary<string, ExtendedSaveSlot>> change)
        {
            if (ReadOnly) throw new InvalidOperationException("Location file is read-only");
            int previousSerial = nextSerialNumber;
            var quick = new Dictionary<int, SaveSlot>(Quick);
            var manual = new Dictionary<string, ExtendedSaveSlot>(Manual);
            try
            {
                change(quick, manual);
                var data = new PersistentData { nextSerialNumber = nextSerialNumber };
                foreach (var item in quick)
                {
                    Validate(item.Value.scene, item.Value.position);
                    data.saveSlots.Add(item.Key, new SerializableSaveSlot(item.Value));
                }
                foreach (var item in manual)
                {
                    Validate(item.Value.scene, item.Value.position);
                    data.extendedSlots.Add(item.Key, new SerializableExtendedSaveSlot(item.Value));
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(data, Formatting.Indented));
                var written = JsonConvert.DeserializeObject<PersistentData>(File.ReadAllText(temp));
                if (written == null || written.saveSlots.Count != quick.Count || written.extendedSlots.Count != manual.Count)
                    throw new InvalidDataException("Location file verification failed");
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                Quick = quick;
                Manual = manual;
            }
            catch
            {
                nextSerialNumber = previousSerial;
                throw;
            }
        }
    }
}

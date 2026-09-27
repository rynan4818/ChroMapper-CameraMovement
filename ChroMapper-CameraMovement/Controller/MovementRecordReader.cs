using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;

namespace ChroMapper_CameraMovement.Controller
{
    internal static class MovementRecordReader
    {
        internal static MovementJson ReadMetaData(string path)
        {
            using (var reader = new BinaryReader(File.OpenRead(path), Encoding.UTF8))
            {
                string json;
                json = reader.ReadString();
                if (json == null)
                    throw new JsonReaderException($"Meta Data Json error {path}");
                var result = JsonConvert.DeserializeObject<MovementJson>(json);
                if (result == null)
                    throw new JsonReaderException($"Meta Data Empty json {path}");
                return result;
            }
        }

        internal static void ReadRecordData(string path, int recordCount, int objectCount, int[] indexes, Vector3 origin, List<MovementData> frames)
        {
            using (var reader = new BinaryReader(File.OpenRead(path), Encoding.UTF8))
            {
                reader.ReadString();
                for (var i = 0; i < recordCount; i++)
                {
                    var movementData = new MovementData();
                    movementData.position = new List<Vector3>();
                    movementData.rotation = new List<Quaternion>();
                    movementData.songTime = reader.ReadSingle();
                    var pos = new Vector3[objectCount];
                    var rot = new Quaternion[objectCount];
                    for (int j = 0; j < objectCount; j++)
                    {
                        pos[j] = new Vector3(
                            reader.ReadSingle() + origin.x,
                            reader.ReadSingle() + origin.y,
                            reader.ReadSingle() + origin.z
                        );
                        rot[j] = new Quaternion(
                            reader.ReadSingle(),
                            reader.ReadSingle(),
                            reader.ReadSingle(),
                            reader.ReadSingle()
                        );
                    }
                    foreach (var movementModel in indexes)
                    {
                        movementData.position.Add(pos[movementModel]);
                        movementData.rotation.Add(rot[movementModel]);
                    }
                    frames.Add(movementData);
                }
            }
        }

    }
}

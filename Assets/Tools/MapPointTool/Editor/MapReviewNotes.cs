using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints
{
    /// <summary>리뷰 메모 핀 1개. 위치는 포인트와 같이 "맵 중앙으로부터의 편차"로 저장한다.</summary>
    [Serializable]
    public sealed class MapReviewPin
    {
        public string id;
        public Vector2 offset;
        public string text = string.Empty;
        public string createdAt;

        public MapReviewPin()
        {
        }

        public MapReviewPin(Vector2 offset)
        {
            id = Guid.NewGuid().ToString("N");
            this.offset = offset;
            createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }
    }

    /// <summary>맵 1개의 리뷰 메모 파일 내용.</summary>
    [Serializable]
    public sealed class MapReviewNoteFile
    {
        public int version = MapReviewNoteStore.CurrentVersion;
        public string mapName;
        public List<MapReviewPin> pins = new List<MapReviewPin>();
    }

    /// <summary>
    /// 리뷰 메모를 맵별 JSON으로 읽고 쓴다. 포인트 내보내기(…_Points_vN 프리팹)와는 완전히 별개다.
    /// 읽지 못한 파일은 절대 덮어쓰지 않고, 쓸 때는 임시 파일에 먼저 쓰고 확인한 뒤 교체한다.
    /// </summary>
    public static class MapReviewNoteStore
    {
        public const int CurrentVersion = 1;
        public const string FileSuffix = ".review.json";

        public static string GetPath(string folder, string mapName)
        {
            return (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/') + "/" + mapName + FileSuffix;
        }

        /// <summary>
        /// 파일이 없으면 빈 메모로 성공한다. 내용이 깨졌거나 더 새로운 버전이면 실패하며,
        /// 이때 호출한 쪽은 저장을 막아 원본 파일을 보존해야 한다.
        /// </summary>
        public static bool TryLoad(string path, string mapName, out MapReviewNoteFile file, out string error)
        {
            file = new MapReviewNoteFile { mapName = mapName };
            error = null;

            if (!File.Exists(path))
            {
                return true;
            }

            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (IOException exception)
            {
                error = "메모 파일을 읽지 못했습니다: " + exception.Message;
                return false;
            }
            catch (UnauthorizedAccessException exception)
            {
                error = "메모 파일을 읽지 못했습니다: " + exception.Message;
                return false;
            }

            if (!TryParse(json, out var parsed, out error))
            {
                return false;
            }

            parsed.mapName = mapName;
            file = parsed;
            return true;
        }

        public static bool TryParse(string json, out MapReviewNoteFile file, out string error)
        {
            file = null;
            error = null;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "메모 파일이 비어 있습니다.";
                return false;
            }

            try
            {
                file = JsonUtility.FromJson<MapReviewNoteFile>(json);
            }
            catch (ArgumentException exception)
            {
                error = "메모 파일 형식이 올바르지 않습니다: " + exception.Message;
                return false;
            }

            if (file == null)
            {
                error = "메모 파일 형식이 올바르지 않습니다.";
                return false;
            }

            if (file.version < 1 || file.version > CurrentVersion)
            {
                error = "지원하지 않는 메모 파일 버전입니다: " + file.version + " (이 툴은 " + CurrentVersion + "까지 지원)";
                file = null;
                return false;
            }

            if (file.pins == null)
            {
                file.pins = new List<MapReviewPin>();
            }

            foreach (var pin in file.pins)
            {
                if (string.IsNullOrEmpty(pin.id))
                {
                    pin.id = Guid.NewGuid().ToString("N");
                }

                if (pin.text == null)
                {
                    pin.text = string.Empty;
                }
            }

            return true;
        }

        public static bool TrySave(string path, MapReviewNoteFile file, out string error)
        {
            error = null;
            if (file == null || string.IsNullOrEmpty(path))
            {
                error = "저장할 메모가 없습니다.";
                return false;
            }

            var temporary = path + ".tmp";
            try
            {
                var folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                file.version = CurrentVersion;
                File.WriteAllText(temporary, JsonUtility.ToJson(file, true));

                // 방금 쓴 내용을 다시 읽어 온전한지 확인한 뒤에만 원본을 바꾼다.
                if (!TryParse(File.ReadAllText(temporary), out var check, out var checkError) || check.pins.Count != file.pins.Count)
                {
                    File.Delete(temporary);
                    error = "저장 내용 확인에 실패했습니다: " + (checkError ?? "핀 개수가 다릅니다.");
                    return false;
                }

                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }

                return true;
            }
            catch (IOException exception)
            {
                error = "메모를 저장하지 못했습니다: " + exception.Message;
            }
            catch (UnauthorizedAccessException exception)
            {
                error = "메모를 저장하지 못했습니다: " + exception.Message;
            }

            return false;
        }
    }
}

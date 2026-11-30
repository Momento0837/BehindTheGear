using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BehindTheGear.Tools.MapPoints.Tests
{
    /// <summary>
    /// 리뷰 메모 JSON 저장·읽기. 프로젝트의 Temp 폴더 아래 임시 폴더만 쓰고 끝나면 지운다
    /// (Assets와 실제 ReviewNotes 폴더는 건드리지 않음).
    /// </summary>
    public sealed class MapReviewNoteStoreTests
    {
        string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Temp", "MapPointToolNoteTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void GetPath_UsesMapNameAndReviewSuffix()
        {
            Assert.AreEqual("Assets/Tools/MapPointTool/ReviewNotes/#1_Forest.review.json",
                MapReviewNoteStore.GetPath("Assets/Tools/MapPointTool/ReviewNotes/", "#1_Forest"));
        }

        [Test]
        public void Load_ReturnsEmptyNotes_WhenFileDoesNotExist()
        {
            var path = MapReviewNoteStore.GetPath(_folder, "#1_Forest");
            Assert.IsTrue(MapReviewNoteStore.TryLoad(path, "#1_Forest", out var file, out var error), error);
            Assert.AreEqual(0, file.pins.Count);
            Assert.AreEqual("#1_Forest", file.mapName);
            Assert.IsFalse(File.Exists(path), "읽기만으로 파일을 만들면 안 됨");
        }

        [Test]
        public void SaveThenLoad_RoundTripsPins_IncludingKoreanAndNewlines()
        {
            var path = MapReviewNoteStore.GetPath(_folder, "#2_Garbage");
            var source = new MapReviewNoteFile { mapName = "#2_Garbage" };
            source.pins.Add(new MapReviewPin(new Vector2(2.5f, -1.25f)) { text = "발판이 너무 높음\n점프로 안 닿음" });
            source.pins.Add(new MapReviewPin(new Vector2(-10f, 3f)) { text = string.Empty });

            Assert.IsTrue(MapReviewNoteStore.TrySave(path, source, out var saveError), saveError);
            Assert.IsFalse(File.Exists(path + ".tmp"), "임시 파일이 남으면 안 됨");

            Assert.IsTrue(MapReviewNoteStore.TryLoad(path, "#2_Garbage", out var loaded, out var loadError), loadError);
            Assert.AreEqual(2, loaded.pins.Count);
            Assert.AreEqual(source.pins[0].id, loaded.pins[0].id);
            Assert.AreEqual("발판이 너무 높음\n점프로 안 닿음", loaded.pins[0].text);
            Assert.AreEqual(2.5f, loaded.pins[0].offset.x, 1e-4f);
            Assert.AreEqual(-1.25f, loaded.pins[0].offset.y, 1e-4f);
            Assert.AreEqual(MapReviewNoteStore.CurrentVersion, loaded.version);
        }

        [Test]
        public void Save_ReplacesExistingFile()
        {
            var path = MapReviewNoteStore.GetPath(_folder, "#3_Market");
            var file = new MapReviewNoteFile { mapName = "#3_Market" };
            file.pins.Add(new MapReviewPin(Vector2.zero) { text = "첫 메모" });
            Assert.IsTrue(MapReviewNoteStore.TrySave(path, file, out _));

            file.pins.Clear();
            Assert.IsTrue(MapReviewNoteStore.TrySave(path, file, out var error), error);
            Assert.IsTrue(MapReviewNoteStore.TryLoad(path, "#3_Market", out var loaded, out _));
            Assert.AreEqual(0, loaded.pins.Count);
        }

        [Test]
        public void Load_Fails_AndLeavesFileUntouched_WhenJsonIsCorrupt()
        {
            var path = MapReviewNoteStore.GetPath(_folder, "#1_Forest");
            const string broken = "{ \"version\": 1, \"pins\": [ { \"id\": ";
            File.WriteAllText(path, broken);

            Assert.IsFalse(MapReviewNoteStore.TryLoad(path, "#1_Forest", out var file, out var error));
            Assert.IsNotEmpty(error);
            Assert.IsNotNull(file, "실패해도 화면이 쓸 빈 메모는 돌려줘야 함");
            Assert.AreEqual(0, file.pins.Count);
            Assert.AreEqual(broken, File.ReadAllText(path), "깨진 파일을 자동으로 고치거나 덮어쓰면 안 됨");
        }

        [Test]
        public void Load_Fails_WhenVersionIsNewerThanSupported()
        {
            var path = MapReviewNoteStore.GetPath(_folder, "#1_Forest");
            File.WriteAllText(path, "{ \"version\": 99, \"mapName\": \"#1_Forest\", \"pins\": [] }");

            Assert.IsFalse(MapReviewNoteStore.TryLoad(path, "#1_Forest", out _, out var error));
            StringAssert.Contains("99", error);
        }

        [Test]
        public void Parse_Fails_OnEmptyText()
        {
            Assert.IsFalse(MapReviewNoteStore.TryParse("   ", out var file, out var error));
            Assert.IsNull(file);
            Assert.IsNotEmpty(error);
        }
    }
}

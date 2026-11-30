using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Data.SqlClient;
using NUnit.Framework;
using SchemaZen.Library;
using SchemaZen.Library.Command;
using SchemaZen.Library.Models;

namespace SchemaZen.Tests {
	[TestFixture]
	public class IncrementalScriptTester {
		private const string DbName = "TEST_INCREMENTAL";
		private const string Marker = "-- untouched by incremental run";
		private string _dir;

		[SetUp]
		public void SetUp() {
			_dir = Path.Combine(Path.GetTempPath(), "schemazen_incremental_" + Guid.NewGuid());
			TestHelper.DropDb(DbName);
			TestHelper.ExecSql($"CREATE DATABASE {DbName}", "");
			TestHelper.ExecBatchSql(@"
CREATE TABLE dbo.Parent (Id int NOT NULL PRIMARY KEY)
GO
CREATE TABLE dbo.Child (Id int NOT NULL PRIMARY KEY, ParentId int NOT NULL)
GO
ALTER TABLE dbo.Child ADD CONSTRAINT FK_Child_Parent FOREIGN KEY (ParentId) REFERENCES dbo.Parent (Id)
GO
CREATE TABLE dbo.Other (Id int NOT NULL PRIMARY KEY)
GO
CREATE PROCEDURE dbo.KeepMe AS SELECT 1
GO
CREATE PROCEDURE dbo.ChangeMe AS SELECT 1
GO
CREATE PROCEDURE dbo.DropMe AS SELECT 1
GO", DbName);
			SqlConnection.ClearAllPools();
		}

		[TearDown]
		public void TearDown() {
			SqlConnection.ClearAllPools();
			TestHelper.DropDb(DbName);
			if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
		}

		private void Script() {
			new ScriptCommand {
				ConnectionString = TestHelper.GetConnString(DbName),
				ScriptDir = _dir,
				Logger = new Logger(true)
			}.Execute(new Dictionary<string, string>(), null, null, null, new List<string>(),
				incremental: true);
			SqlConnection.ClearAllPools();
		}

		private string FilePath(string dir, string name) {
			return Path.Combine(_dir, dir, name + ".sql");
		}

		private void Mark(string dir, string name) {
			File.AppendAllText(FilePath(dir, name), Marker);
		}

		private bool IsMarked(string dir, string name) {
			return File.ReadAllText(FilePath(dir, name)).Contains(Marker);
		}

		[Test]
		public void FirstRunScriptsEverythingAndSavesState() {
			Script();

			Assert.IsTrue(ScriptState.Exists(_dir));
			Assert.IsTrue(File.Exists(FilePath("tables", "Parent")));
			Assert.IsTrue(File.Exists(FilePath("procedures", "KeepMe")));
			Assert.IsTrue(File.Exists(FilePath("foreign_keys", "Child")));
			var state = ScriptState.Load(_dir);
			Assert.AreEqual(DbName, state.Database);
		}

		[Test]
		public void SecondRunOnlyRewritesChangedObjects() {
			Script();
			foreach (var (dir, name) in new[] {
				("tables", "Other"), ("tables", "Child"), ("foreign_keys", "Child"),
				("procedures", "KeepMe"), ("procedures", "ChangeMe")
			}) {
				Mark(dir, name);
			}

			// modify_date has ~3ms resolution: make sure the changes are clearly later
			Thread.Sleep(100);
			TestHelper.ExecBatchSql(@"
ALTER PROCEDURE dbo.ChangeMe AS SELECT 2
GO
DROP PROCEDURE dbo.DropMe
GO
CREATE PROCEDURE dbo.NewOne AS SELECT 3
GO
ALTER TABLE dbo.Child ADD Note varchar(10) NULL
GO", DbName);
			SqlConnection.ClearAllPools();

			Script();

			Assert.IsTrue(IsMarked("tables", "Other"), "unchanged table was rewritten");
			Assert.IsTrue(IsMarked("procedures", "KeepMe"), "unchanged proc was rewritten");
			Assert.IsFalse(IsMarked("procedures", "ChangeMe"), "changed proc was not rewritten");
			StringAssert.Contains("SELECT 2", File.ReadAllText(FilePath("procedures", "ChangeMe")));
			Assert.IsFalse(IsMarked("tables", "Child"), "changed table was not rewritten");
			StringAssert.Contains("Note", File.ReadAllText(FilePath("tables", "Child")));
			Assert.IsFalse(IsMarked("foreign_keys", "Child"),
				"foreign keys of a changed table were not rewritten");
			StringAssert.Contains("FK_Child_Parent",
				File.ReadAllText(FilePath("foreign_keys", "Child")));
			Assert.IsFalse(File.Exists(FilePath("procedures", "DropMe")),
				"dropped proc's script was not deleted");
			Assert.IsTrue(File.Exists(FilePath("procedures", "NewOne")));
		}

		[Test]
		public void UnchangedRoutinesAreNotRead() {
			Script();
			Thread.Sleep(100);
			TestHelper.ExecSql("ALTER PROCEDURE dbo.ChangeMe AS SELECT 2", DbName);
			SqlConnection.ClearAllPools();

			var db = new Database { Connection = TestHelper.GetConnString(DbName), Dir = _dir };
			var changes = db.LoadChangedObjects(ScriptState.Load(_dir));
			db.Load(changes);

			CollectionAssert.AreEquivalent(new[] { "ChangeMe" },
				db.Routines.Select(r => r.Name).ToArray());
			// tables are always read in full
			Assert.AreEqual(3, db.Tables.Count);

			db.ScriptToDir(null, null, changes);
			Assert.IsTrue(File.Exists(FilePath("procedures", "KeepMe")),
				"script of an unread, unchanged proc was deleted");
		}

		[Test]
		public void MissingScriptOfUnchangedRoutineIsRestored() {
			Script();
			File.Delete(FilePath("procedures", "KeepMe"));

			Script();

			StringAssert.Contains("KeepMe", File.ReadAllText(FilePath("procedures", "KeepMe")));
		}

		[Test]
		public void FullScriptAfterIncrementalLoadIsRefused() {
			Script();
			var db = new Database { Connection = TestHelper.GetConnString(DbName), Dir = _dir };
			db.Load(db.LoadChangedObjects(ScriptState.Load(_dir)));

			Assert.Throws<InvalidOperationException>(() => db.ScriptToDir());
		}

		[Test]
		public void ServerUtcOffsetChangeDoesNotMissChanges() {
			Script();
			Mark("procedures", "ChangeMe");

			// simulate the server's local clock having been an hour ahead at the last run
			// (e.g. it has since left daylight saving time): the saved UTC instant must win
			var state = ScriptState.Load(_dir);
			state.LastRunServerLocal = state.LastRunServerLocal.AddHours(1);
			state.Save(_dir);

			Thread.Sleep(100);
			TestHelper.ExecSql("ALTER PROCEDURE dbo.ChangeMe AS SELECT 2", DbName);
			SqlConnection.ClearAllPools();

			Script();

			Assert.IsFalse(IsMarked("procedures", "ChangeMe"));
		}
	}
}

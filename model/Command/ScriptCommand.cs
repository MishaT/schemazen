using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SchemaZen.Library.Models;

namespace SchemaZen.Library.Command {
	public class ScriptCommand : BaseCommand {
		public void Execute(Dictionary<string, string> namesAndSchemas, string dataTablesPattern,
			string dataTablesExcludePattern,
			string tableHint, List<string> filteredTypes, bool incremental = false) {
			// a directory left by a previous incremental run is ours to update
			var canUpdateInPlace = incremental && ScriptState.Exists(ScriptDir);
			if (!Overwrite && !canUpdateInPlace && Directory.Exists(ScriptDir)) {
				var message = $"{ScriptDir} already exists - you must set overwrite to true";
				throw new InvalidOperationException(message);
			}

			var db = CreateDatabase(filteredTypes);

			ScriptState runState = null;
			ChangeSet changes = null;
			if (incremental) {
				// read the server clock before loading, so changes made during this run are
				// picked up by the next one
				runState = db.CaptureScriptState();
				changes = LoadChangedObjects(db, runState);
			}

			Logger.Log(TraceLevel.Verbose, "Loading database schema...");
			db.Load(changes);
			Logger.Log(TraceLevel.Verbose, "Database schema loaded.");

			foreach (var nameAndSchema in namesAndSchemas) {
				AddDataTable(db, nameAndSchema.Key, nameAndSchema.Value);
			}

			if (!string.IsNullOrEmpty(dataTablesPattern) ||
				!string.IsNullOrEmpty(dataTablesExcludePattern)) {
				var tables = db.FindTablesRegEx(dataTablesPattern, dataTablesExcludePattern);
				foreach (var t in tables.Where(t => !db.DataTables.Contains(t))) {
					db.DataTables.Add(t);
				}
			}

			db.ScriptToDir(tableHint, Logger.Log, changes);
			runState?.Save(ScriptDir);

			Logger.Log(TraceLevel.Info,
				$"{Environment.NewLine}Snapshot successfully created at {db.Dir}");
			var routinesWithWarnings = db.Routines.Select(r => new {
				Routine = r,
				Warnings = r.Warnings().ToList()
			}).Where(r => r.Warnings.Any()).ToList();
			if (routinesWithWarnings.Any()) {
				Logger.Log(TraceLevel.Info, "With the following warnings:");
				var warnings = routinesWithWarnings.SelectMany(r => r.Warnings.Select(
					w => $"- {r.Routine.RoutineType} [{r.Routine.Owner}].[{r.Routine.Name}]: {w}"));
				foreach (var warning in warnings) {
					Logger.Log(TraceLevel.Warning, warning);
				}
			}
		}

		/// <returns>The changed objects, or null when everything must be scripted.</returns>
		private ChangeSet LoadChangedObjects(Database db, ScriptState current) {
			var previous = ScriptState.Load(ScriptDir);
			if (previous == null) {
				Logger.Log(TraceLevel.Info, "No previous run found - scripting all objects.");
				return null;
			}

			if (!previous.IsSameTargetAs(current)) {
				Logger.Log(TraceLevel.Info,
					"The previous run scripted a different server, database or set of types - scripting all objects.");
				return null;
			}

			Logger.Log(TraceLevel.Info,
				$"Scripting objects changed since the last run ({previous.LastRunUtc:yyyy-MM-dd HH:mm:ss} UTC)...");
			return db.LoadChangedObjects(previous);
		}
	}
}

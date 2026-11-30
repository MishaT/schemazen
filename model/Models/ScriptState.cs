using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace SchemaZen.Library.Models {
	/// <summary>
	/// What an incremental script run needs to remember about the previous run. It is
	/// saved in the script directory once a run succeeds.
	/// </summary>
	/// <remarks>
	/// The timestamp always comes from the database server's clock, never the client's:
	/// sys.objects.modify_date is recorded in the server's local time, and the client may be
	/// in a different timezone (or have a skewed clock). Both the server's local time and
	/// the same instant in UTC are kept, so the next run can compare in the server's
	/// current local time even if its UTC offset changed in between (daylight saving, or the
	/// server being moved). See <see cref="Models.Database.LoadChangedObjects" />.
	/// </remarks>
	[DataContract]
	public class ScriptState {
		public const string FileName = ".schemazen-state.json";

		private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
		private const string LocalFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";

		[DataMember(Order = 1)]
		public string Server { get; set; }

		[DataMember(Order = 2)]
		public string Database { get; set; }

		/// <summary>Server time at the start of the run, as a UTC instant.</summary>
		public DateTimeOffset LastRunUtc { get; set; }

		/// <summary>Server time at the start of the run, in the server's local time.</summary>
		public DateTime LastRunServerLocal { get; set; }

		/// <summary>The object types that were scripted (see <see cref="Models.Database.Dirs" />).</summary>
		[DataMember(Order = 5)]
		public List<string> ScriptedTypes { get; set; } = new List<string>();

		// dates are stored as ISO 8601 strings: the serializer's own date format is unreadable
		[DataMember(Name = "LastRunUtc", Order = 3)]
		private string LastRunUtcText {
			get => LastRunUtc.UtcDateTime.ToString(UtcFormat, CultureInfo.InvariantCulture);
			set => LastRunUtc = new DateTimeOffset(DateTime.ParseExact(value, UtcFormat,
				CultureInfo.InvariantCulture,
				DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal));
		}

		[DataMember(Name = "LastRunServerLocal", Order = 4)]
		private string LastRunServerLocalText {
			get => LastRunServerLocal.ToString(LocalFormat, CultureInfo.InvariantCulture);
			set => LastRunServerLocal = DateTime.ParseExact(value, LocalFormat,
				CultureInfo.InvariantCulture);
		}

		public static string PathFor(string scriptDir) {
			return Path.Combine(scriptDir, FileName);
		}

		public static bool Exists(string scriptDir) {
			return File.Exists(PathFor(scriptDir));
		}

		/// <returns>The saved state, or null if there is none or it can't be read.</returns>
		public static ScriptState Load(string scriptDir) {
			var path = PathFor(scriptDir);
			if (!File.Exists(path)) return null;
			try {
				using (var stream = File.OpenRead(path)) {
					return (ScriptState)new DataContractJsonSerializer(typeof(ScriptState))
						.ReadObject(stream);
				}
			} catch (Exception ex) when (ex is SerializationException ||
				ex is FormatException || ex is XmlException) {
				return null;
			}
		}

		public void Save(string scriptDir) {
			using (var stream = File.Create(PathFor(scriptDir)))
			using (var writer = JsonReaderWriterFactory.CreateJsonWriter(
				stream, new UTF8Encoding(false), false, true)) {
				new DataContractJsonSerializer(typeof(ScriptState)).WriteObject(writer, this);
			}
		}

		/// <summary>
		/// True when both runs scripted the same database with the same object types, so the
		/// files on disk can be updated incrementally.
		/// </summary>
		public bool IsSameTargetAs(ScriptState other) {
			return other != null &&
				string.Equals(Server, other.Server, StringComparison.OrdinalIgnoreCase) &&
				string.Equals(Database, other.Database, StringComparison.OrdinalIgnoreCase) &&
				ScriptedTypes.SequenceEqual(other.ScriptedTypes, StringComparer.OrdinalIgnoreCase);
		}
	}
}

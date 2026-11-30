using System;
using System.Collections.Generic;

namespace SchemaZen.Library.Models {
	/// <summary>
	/// The objects changed since a previous incremental run, from
	/// <see cref="Database.LoadChangedObjects" />.
	/// </summary>
	public class ChangeSet {
		/// <summary>
		/// The cutoff in the server's local time (the same clock as modify_date). Objects
		/// modified at or after it count as changed.
		/// </summary>
		public DateTime Since { get; set; }

		/// <summary>
		/// Keys ("schema|name") of changed objects, including the parents of changed child objects
		/// (e.g. the table of a changed constraint).
		/// </summary>
		public ISet<string> Keys { get; set; } =
			new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public static string Key(string schema, string name) {
			return (schema ?? "") + "|" + name;
		}

		public bool Contains(string schema, string name) {
			return Keys.Contains(Key(schema, name));
		}
	}
}

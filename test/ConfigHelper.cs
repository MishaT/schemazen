using System;
using System.Configuration;

namespace SchemaZen.Tests {
	public class ConfigHelper {
		// Under `dotnet test` the entry assembly is testhost, so ConfigurationManager.AppSettings
		// would read testhost.dll.config. Load Tests.dll.config explicitly instead.
		private static readonly Lazy<Configuration> _config = new Lazy<Configuration>(() =>
			ConfigurationManager.OpenExeConfiguration(typeof(ConfigHelper).Assembly.Location));

		public static string TestDB => GetSetting("testdb");

		public static string TestSchemaDir => GetSetting("test_schema_dir");

		public static string SqlDbDiffPath => GetSetting("SqlDbDiffPath");

		private static string GetSetting(string key) {
			var val = Environment.GetEnvironmentVariable(key);
			return val ?? _config.Value.AppSettings.Settings[key]?.Value;
		}
	}
}

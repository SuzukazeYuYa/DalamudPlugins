using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace DeepDungeon.Fsd.Dalamud.Runtime
{
	internal sealed class DeepDungeonRunRecorder : IDisposable
	{
		internal const int MaxRetainedRunLogFiles = 10;
		private const int FileOpenAttempts = 8;

		private string _filePath = string.Empty;
		private StreamWriter? _writer;
		private bool _recordingFailed;
		private readonly JsonSerializerOptions _jsonOptions = new()
		{
			WriteIndented = false
		};
		private bool _disposed;

		public DeepDungeonRunRecorder(string sessionName)
		{
			StartedAtUtc = DateTime.UtcNow;
			string logDir = string.Empty;
			try
			{
				logDir = GetLogDirectory();
				Directory.CreateDirectory(logDir);
				string safeSessionName = SanitizeFileSegment(sessionName);
				string timestamp = StartedAtUtc.ToString("yyyyMMdd-HHmmssfff");
				// 同一秒內重複開跑、或別的行程／掃毒軟體佔著同名檔案時，往後加序號直到寫得進去。
				// 記錄只是輔助資訊，寫不了也不能讓掛機停擺。
				for (int attempt = 0; attempt < FileOpenAttempts && _writer == null; attempt++)
				{
					string suffix = attempt == 0 ? string.Empty : $"-{attempt}";
					string path = Path.Combine(logDir, $"{timestamp}-{safeSessionName}{suffix}.jsonl");
					try
					{
						_writer = new StreamWriter(path, append: false, new UTF8Encoding(false))
						{
							AutoFlush = true
						};
						_filePath = path;
					}
					catch (IOException) { }
					catch (UnauthorizedAccessException) { }
				}

				if (_writer == null)
				{
					_filePath = Path.Combine(logDir, $"{timestamp}-{safeSessionName}.jsonl");
					LogWarning($"[RunRecorder] Could not open any run log under '{logDir}'; this run continues without run-log recording.");
				}
			}
			catch (Exception ex)
			{
				LogWarning($"[RunRecorder] Run log initialization failed; this run continues without run-log recording: {ex.Message}");
			}

			if (logDir.Length != 0)
				RetainApplicableRunLogFiles(logDir, _filePath);
		}

		public string FilePath => _filePath;
		public DateTime StartedAtUtc { get; }

		public static string GetLogDirectory()
		{
			var baseDir = Service.PluginInterface.GetPluginConfigDirectory();
			return Path.Combine(baseDir, "DeepDungeonRuns");
		}

		internal static void RetainApplicableRunLogFiles(string logDirectory, string activeFilePath,
			string searchPattern = "*.jsonl")
		{
			try
			{
				string[] paths = Directory.GetFiles(logDirectory, searchPattern);
				if (paths.Length <= MaxRetainedRunLogFiles)
					return;

				string activeFullPath = Path.GetFullPath(activeFilePath);
				var entries = new FileInfo[paths.Length];
				for (int i = 0; i < paths.Length; i++)
					entries[i] = new FileInfo(paths[i]);

				Array.Sort(entries, CompareNewestFirst);

				var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
				{
					activeFullPath
				};

				for (int i = 0; i < entries.Length && keep.Count < MaxRetainedRunLogFiles; i++)
					keep.Add(entries[i].FullName);

				for (int i = 0; i < entries.Length; i++)
				{
					if (keep.Contains(entries[i].FullName))
						continue;
					// 被其他行程佔用的舊檔刪不掉就留著，清理失敗不影響執行。
					try { entries[i].Delete(); }
					catch (IOException) { }
					catch (UnauthorizedAccessException) { }
				}
			}
			catch (Exception)
			{
				// 清理歷史記錄失敗與掛機無關，一律吞掉。
			}
		}

		private static int CompareNewestFirst(FileInfo left, FileInfo right)
		{
			int byTime = right.LastWriteTimeUtc.CompareTo(left.LastWriteTimeUtc);
			if (byTime != 0)
				return byTime;
			return string.CompareOrdinal(right.Name, left.Name);
		}

		public void Record(string eventType, object? data)
		{
			if (_disposed || _recordingFailed || _writer == null)
				return;

			try
			{
				var envelope = new
				{
					timestampUtc = DateTime.UtcNow,
					eventType,
					data
				};

				string json = JsonSerializer.Serialize(envelope, _jsonOptions);
				_writer.WriteLine(json);
			}
			catch (Exception ex)
			{
				// 寫檔失敗（被佔用、磁碟滿、權限）只停用本輪記錄，絕不影響掛機主流程。
				_recordingFailed = true;
				LogWarning($"[RunRecorder] Run log writing disabled for this run: {ex.Message}");
			}
		}

		public void Dispose()
		{
			if (_disposed)
				return;

			_disposed = true;
			try { _writer?.Dispose(); } catch { }
			_writer = null;
		}

		private static void LogWarning(string message)
		{
			try { Service.Log.Warning(message); } catch { }
		}

		private static string SanitizeFileSegment(string value)
		{
			if (string.IsNullOrWhiteSpace(value))
				return "run";

			var invalid = Path.GetInvalidFileNameChars();
			var chars = value.ToCharArray();
			for (int i = 0; i < chars.Length; i++)
			{
				if (Array.IndexOf(invalid, chars[i]) >= 0)
				{
					chars[i] = '_';
				}
			}

			return new string(chars);
		}
	}
}

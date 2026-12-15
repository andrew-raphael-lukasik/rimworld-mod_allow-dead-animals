using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace AllowDeadAnimals.Tests
{
	public class RimWorldSmokeTests
	{
		static readonly string ModRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
		static readonly string RimWorldDir = Path.GetFullPath(Path.Combine(ModRoot, "..", ".."));

		[Fact]
		[Trait("Category", "Smoke")]
		public void RimWorld17_HeadlessBoot_LoadsModWithoutErrors()
		{
			string exePath = Path.Combine(RimWorldDir, OperatingSystem.IsWindows() ? "RimWorldWin64.exe" : "RimWorld");
			if (!File.Exists(exePath))
				return; // Skip cleanly on environments without a local RimWorld installation

			string tempSaveData = Path.Combine(Path.GetTempPath(), $"rw_smoke_ada_{Guid.NewGuid():N}");
			string configDir = Path.Combine(tempSaveData, "Config");
			Directory.CreateDirectory(configDir);

			string modsConfigPath = Path.Combine(configDir, "ModsConfig.xml");
			File.WriteAllText(modsConfigPath,
				"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
				"<ModsConfigData>\n" +
				"  <version>1.7</version>\n" +
				"  <activeMods>\n" +
				"    <li>ludeon.rimworld</li>\n" +
				"    <li>andrewraphaellukasik.allowdeadanimals</li>\n" +
				"  </activeMods>\n" +
				"  <knownExpansions />\n" +
				"</ModsConfigData>\n");

			try
			{
				var psi = new ProcessStartInfo
				{
					FileName = exePath,
					Arguments = $"-headless -QuitAfterBoot -NoCrashDialog -savedatafolder=\"{tempSaveData}\"",
					WorkingDirectory = RimWorldDir,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					UseShellExecute = false,
					CreateNoWindow = true
				};

				using var proc = Process.Start(psi);
				Assert.NotNull(proc);

				string stdout = proc!.StandardOutput.ReadToEnd();
				string stderr = proc.StandardError.ReadToEnd();
				bool exited = proc.WaitForExit(90_000);
				if (!exited)
				{
					proc.Kill(entireProcessTree: true);
					Assert.Fail("RimWorld headless smoke test timed out after 90s.");
				}

				string combined = stdout + "\n" + stderr;
				Assert.True(proc.ExitCode == 0, $"RimWorld exited with code {proc.ExitCode}.\n{combined}");
				Assert.Contains("RimWorld 1.7", combined);

				// Ensure RimWorld kept our mod active and did not reset ModsConfig.xml
				string finalModsConfig = File.ReadAllText(modsConfigPath);
				Assert.Contains("andrewraphaellukasik.allowdeadanimals", finalModsConfig, StringComparison.OrdinalIgnoreCase);

				// Ensure no error or exception references our mod or missing types/methods
				var modErrors = combined
					.Split('\n')
					.Where(line =>
						(line.Contains("AllowDeadAnimals", StringComparison.OrdinalIgnoreCase)
						 || line.Contains("allow-dead-animals", StringComparison.OrdinalIgnoreCase)
						 || line.Contains("TypeLoadException", StringComparison.Ordinal)
						 || line.Contains("MissingMethodException", StringComparison.Ordinal)
						 || line.Contains("MissingFieldException", StringComparison.Ordinal))
						&& (line.Contains("ERROR", StringComparison.OrdinalIgnoreCase)
						 || line.Contains("Exception", StringComparison.OrdinalIgnoreCase)))
					.ToList();

				Assert.True(modErrors.Count == 0, "RimWorld logged errors for AllowDeadAnimals:\n" + string.Join("\n", modErrors));
			}
			finally
			{
				if (Directory.Exists(tempSaveData))
					Directory.Delete(tempSaveData, recursive: true);
			}
		}
	}
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Xml.Linq;
using RimWorld;
using Verse;
using Xunit;

namespace AllowDeadAnimals.Tests
{
	public class AllowDeadAnimalsTests
	{
		static readonly string ModRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

		static void EnsurePrefsInitialized()
		{
			var dataField = typeof(Prefs).GetField("data", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			if (dataField != null && dataField.GetValue(null) == null)
				dataField.SetValue(null, Activator.CreateInstance(dataField.FieldType));
		}

		// ============================================================
		// 1. Race filtering (Animal, Insect, Humanlike, Mechanoid, Anomaly)
		// ============================================================

		[Fact]
		public void MatchesRaceFilter_DefaultSettings_AllowsOnlyAnimals()
		{
			var s = new AllowDeadAnimalsModSettings();

			Assert.True(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: true, isInsect: false, isHumanlike: false, isMechanoid: false, isAnomalyEntity: false, s));
			// Insects in RimWorld have both Animal=true and Insect=true; must NOT be matched by allowAnimal alone
			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: true, isInsect: true, isHumanlike: false, isMechanoid: false, isAnomalyEntity: false, s));
			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: false, isInsect: false, isHumanlike: true, isMechanoid: false, isAnomalyEntity: false, s));
			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: false, isInsect: false, isHumanlike: false, isMechanoid: true, isAnomalyEntity: false, s));
			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: false, isInsect: false, isHumanlike: false, isMechanoid: false, isAnomalyEntity: true, s));
			// Anomaly entity that might also report Animal=true must still require allowEntity
			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(isAnimal: true, isInsect: false, isHumanlike: false, isMechanoid: false, isAnomalyEntity: true, s));
		}

		[Theory]
		[InlineData(true, false, false, false, false)]
		[InlineData(false, true, false, false, false)]
		[InlineData(false, false, true, false, false)]
		[InlineData(false, false, false, true, false)]
		[InlineData(false, false, false, false, true)]
		public void MatchesRaceFilter_EachCategoryControlledIndependently(bool animal, bool insect, bool humanlike, bool mechanoid, bool entity)
		{
			var s = new AllowDeadAnimalsModSettings
			{
				allowAnimal = animal,
				allowInsect = insect,
				allowHumanlike = humanlike,
				allowMechanoid = mechanoid,
				allowEntity = entity
			};

			Assert.Equal(animal, AllowDeadAnimalsMapComponent.MatchesRaceFilter(true, false, false, false, false, s));
			Assert.Equal(insect, AllowDeadAnimalsMapComponent.MatchesRaceFilter(true, true, false, false, false, s));
			Assert.Equal(humanlike, AllowDeadAnimalsMapComponent.MatchesRaceFilter(false, false, true, false, false, s));
			Assert.Equal(mechanoid, AllowDeadAnimalsMapComponent.MatchesRaceFilter(false, false, false, true, false, s));
			Assert.Equal(entity, AllowDeadAnimalsMapComponent.MatchesRaceFilter(false, false, false, false, true, s));
			Assert.Equal(entity, AllowDeadAnimalsMapComponent.MatchesRaceFilter(true, false, true, false, true, s));
		}

		[Fact]
		public void MatchesRaceFilter_NoFlagsSet_ReturnsFalse()
		{
			var s = new AllowDeadAnimalsModSettings
			{
				allowAnimal = true,
				allowInsect = true,
				allowHumanlike = true,
				allowMechanoid = true,
				allowEntity = true
			};

			Assert.False(AllowDeadAnimalsMapComponent.MatchesRaceFilter(false, false, false, false, false, s));
		}

		// ============================================================
		// 2. Corpse eligibility (freshness, age, mass, fog, forbidden)
		// ============================================================

		[Fact]
		public void ShouldProcessCorpse_ValidFreshCorpse_ReturnsTrue()
		{
			Assert.True(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				isDestroyed: false,
				isForbidden: true,
				isFogged: false,
				isAlreadyAllowed: false,
				rotStage: RotStage.Fresh,
				ticksGame: 5000,
				timeOfDeath: 2999, // age = 2001 > 2000
				matchesRace: true,
				mass: 10f,
				massThreshold: 10f
			));
		}

		[Theory]
		[InlineData(RotStage.Rotting)]
		[InlineData(RotStage.Dessicated)]
		public void ShouldProcessCorpse_SpoiledOrDessicated_ReturnsFalse(RotStage rotStage)
		{
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				isDestroyed: false, isForbidden: true, isFogged: false, isAlreadyAllowed: false,
				rotStage: rotStage, ticksGame: 5000, timeOfDeath: 0,
				matchesRace: true, mass: 50f, massThreshold: 10f));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1000)]
		[InlineData(2000)]
		public void ShouldProcessCorpse_TooFreshStillBeingEaten_ReturnsFalse(int age)
		{
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				isDestroyed: false, isForbidden: true, isFogged: false, isAlreadyAllowed: false,
				rotStage: RotStage.Fresh, ticksGame: 10000, timeOfDeath: 10000 - age,
				matchesRace: true, mass: 50f, massThreshold: 10f));
		}

		[Theory]
		[InlineData(0f, 0f, true)]     // 0 threshold disables mass filter (even 0-mass modded corpses/urchins)
		[InlineData(0.01f, 0f, true)]
		[InlineData(9.99f, 10f, false)]
		[InlineData(10f, 10f, true)]   // exact threshold is included
		[InlineData(25f, 10f, true)]
		public void ShouldProcessCorpse_MassThresholdBoundaries(float mass, float threshold, bool expected)
		{
			Assert.Equal(expected, AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				isDestroyed: false, isForbidden: true, isFogged: false, isAlreadyAllowed: false,
				rotStage: RotStage.Fresh, ticksGame: 5000, timeOfDeath: 0,
				matchesRace: true, mass: mass, massThreshold: threshold));
		}

		[Fact]
		public void ShouldProcessCorpse_RejectsDestroyedAllowedFoggedAlreadySeenOrWrongRace()
		{
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(true, true, false, false, RotStage.Fresh, 5000, 0, true, 50f, 10f));
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(false, false, false, false, RotStage.Fresh, 5000, 0, true, 50f, 10f));
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(false, true, true, false, RotStage.Fresh, 5000, 0, true, 50f, 10f));
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(false, true, false, true, RotStage.Fresh, 5000, 0, true, 50f, 10f));
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(false, true, false, false, RotStage.Fresh, 5000, 0, false, 50f, 10f));
		}

		// ============================================================
		// 3. Scan workflow, permanent forbid, notify-only, tick timing
		// ============================================================

		sealed class FakeCorpse
		{
			public string Name;
			public bool Forbidden = true;
			public bool Fogged = false;
			public RotStage Rot = RotStage.Fresh;
			public int DeathTick;
			public float Mass = 50f;
			public bool MatchesRace = true;
		}

		[Fact]
		public void ProcessPendingQueue_AllowsOnceAtReadyTickAndRespectsSubsequentManualForbid()
		{
			var settings = new AllowDeadAnimalsModSettings { allow = true, notify = true, mass_threshold = 10f };
			var pending = new List<PendingEntry<FakeCorpse>>();
			var pendingSet = new HashSet<FakeCorpse>();
			var allowedAlready = new HashSet<FakeCorpse>();
			var deer = new FakeCorpse { Name = "Deer", DeathTick = 0 };

			pending.Add(new PendingEntry<FakeCorpse>(deer, readyTick: 2001));
			pendingSet.Add(deer);

			int allowCalls = 0, notifyCalls = 0;
			int callerThread = Environment.CurrentManagedThreadId;
			int actionThread = -1;

			// Before readyTick: nothing processed, nextReadyTick == 2001
			int next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, ticksGame: 1500, settings,
				c => AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
					false, c.Forbidden, c.Fogged, allowedAlready.Contains(c), c.Rot, 1500, c.DeathTick, c.MatchesRace, c.Mass, settings.mass_threshold),
				c => { actionThread = Environment.CurrentManagedThreadId; c.Forbidden = false; allowCalls++; },
				c => { notifyCalls++; });

			Assert.Equal(2001, next);
			Assert.True(deer.Forbidden);
			Assert.Equal(0, allowCalls);
			Assert.Single(pending);

			// At readyTick: processed synchronously on main thread and removed from pending!
			next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, ticksGame: 2001, settings,
				c => AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
					false, c.Forbidden, c.Fogged, allowedAlready.Contains(c), c.Rot, 2001, c.DeathTick, c.MatchesRace, c.Mass, settings.mass_threshold),
				c => { actionThread = Environment.CurrentManagedThreadId; c.Forbidden = false; allowCalls++; },
				c => { notifyCalls++; });

			Assert.Equal(int.MaxValue, next);
			Assert.False(deer.Forbidden);
			Assert.Equal(1, allowCalls);
			Assert.Equal(1, notifyCalls);
			Assert.Equal(callerThread, actionThread);
			Assert.Empty(pending);
			Assert.Empty(pendingSet);
			Assert.Contains(deer, allowedAlready);

			// Player manually forbids corpse -> since ThingSpawned does NOT fire, pending stays empty and corpse stays forbidden!
			deer.Forbidden = true;
			next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, ticksGame: 3000, settings,
				c => true, c => { c.Forbidden = false; allowCalls++; }, _ => notifyCalls++);
			Assert.True(deer.Forbidden);
			Assert.Equal(1, allowCalls);
			Assert.Equal(int.MaxValue, next);
		}

		[Fact]
		public void ProcessPendingQueue_NotifyOnlyMode_DoesNotUnforbid()
		{
			var settings = new AllowDeadAnimalsModSettings { allow = false, notify = true };
			var deer = new FakeCorpse { Name = "Deer" };
			var pending = new List<PendingEntry<FakeCorpse>> { new PendingEntry<FakeCorpse>(deer, 100) };
			var pendingSet = new HashSet<FakeCorpse> { deer };
			var allowedAlready = new HashSet<FakeCorpse>();
			int allowCalls = 0, notifyCalls = 0;

			AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, 100, settings,
				c => true,
				c => { c.Forbidden = false; allowCalls++; },
				c => { notifyCalls++; });

			Assert.True(deer.Forbidden);
			Assert.Equal(0, allowCalls);
			Assert.Equal(1, notifyCalls);
			Assert.Contains(deer, allowedAlready);
		}

		[Fact]
		public void ProcessPendingQueue_AllowOnlyMode_DoesNotNotify()
		{
			var settings = new AllowDeadAnimalsModSettings { allow = true, notify = false };
			var deer = new FakeCorpse { Name = "Deer" };
			var pending = new List<PendingEntry<FakeCorpse>> { new PendingEntry<FakeCorpse>(deer, 100) };
			var pendingSet = new HashSet<FakeCorpse> { deer };
			var allowedAlready = new HashSet<FakeCorpse>();
			int allowCalls = 0, notifyCalls = 0;

			AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, 100, settings,
				c => true,
				c => { c.Forbidden = false; allowCalls++; },
				c => { notifyCalls++; });

			Assert.False(deer.Forbidden);
			Assert.Equal(1, allowCalls);
			Assert.Equal(0, notifyCalls);
		}

		[Fact]
		public void ProcessPendingQueue_BothDisabled_DefersWithoutDroppingOrPopulatingAllowedAlready()
		{
			var settings = new AllowDeadAnimalsModSettings { allow = false, notify = false };
			var deer = new FakeCorpse { Name = "Deer" };
			var pending = new List<PendingEntry<FakeCorpse>> { new PendingEntry<FakeCorpse>(deer, 100) };
			var pendingSet = new HashSet<FakeCorpse> { deer };
			var allowedAlready = new HashSet<FakeCorpse>();

			int next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, 100, settings,
				c => true, c => c.Forbidden = false, _ => { });

			Assert.Equal(100 + AllowDeadAnimalsMapComponent.k_combat_recheck_ticks, next);
			Assert.True(deer.Forbidden);
			Assert.Single(pending);
			Assert.Empty(allowedAlready);
		}

		[Fact]
		public void ProcessPendingQueue_PauseDuringCombat_DefersUntilHostilesCleared()
		{
			var settings = new AllowDeadAnimalsModSettings { allow = true, notify = true, pauseDuringCombat = true };
			var deer = new FakeCorpse { Name = "Deer" };
			var pending = new List<PendingEntry<FakeCorpse>> { new PendingEntry<FakeCorpse>(deer, 100) };
			var pendingSet = new HashSet<FakeCorpse> { deer };
			var allowedAlready = new HashSet<FakeCorpse>();
			int calls = 0;

			// Hostiles present -> deferred by k_combat_recheck_ticks, corpse stays in pending!
			int next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, 100, settings,
				c => true, c => { c.Forbidden = false; calls++; }, _ => { },
				hostileThreatPresent: true);

			Assert.Equal(100 + AllowDeadAnimalsMapComponent.k_combat_recheck_ticks, next);
			Assert.True(deer.Forbidden);
			Assert.Equal(0, calls);
			Assert.Single(pending);

			// Threat cleared -> now allowed immediately!
			next = AllowDeadAnimalsMapComponent.ProcessPendingQueue(
				pending, pendingSet, allowedAlready, next, settings,
				c => true, c => { c.Forbidden = false; calls++; }, _ => { },
				hostileThreatPresent: false);

			Assert.Equal(int.MaxValue, next);
			Assert.False(deer.Forbidden);
			Assert.Equal(1, calls);
			Assert.Empty(pending);
		}

		[Theory]
		[InlineData(true, true, false)]  // colony pet ignored when ignoreColonyOwned=true
		[InlineData(true, false, true)]  // colony pet allowed when ignoreColonyOwned=false
		[InlineData(false, true, true)]  // wild animal allowed even when ignoreColonyOwned=true
		public void ShouldProcessCorpse_IgnoreColonyOwned(bool isColonyOwned, bool ignoreColonyOwned, bool expected)
		{
			Assert.Equal(expected, AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				false, true, false, false, RotStage.Fresh, 5000, 0, true, 50f, 10f,
				isColonyOwned: isColonyOwned, ignoreColonyOwned: ignoreColonyOwned));
		}

		[Fact]
		public void GetMassThresholdForCategory_GlobalVsPerCategory()
		{
			var s = new AllowDeadAnimalsModSettings
			{
				mass_threshold = 20f,
				usePerCategoryMassThreshold = false,
				massThresholdInsect = 5f,
				massThresholdHumanlike = 30f,
				massThresholdMechanoid = 0f,
				massThresholdEntity = 15f
			};

			// Global mode: every category uses mass_threshold
			Assert.Equal(20f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Animal, s));
			Assert.Equal(20f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Mechanoid, s));
			Assert.Equal(20f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Insect, s));

			// Per-category mode: e.g. allow all mechs (0 kg) while requiring >= 20 kg for animals
			s.usePerCategoryMassThreshold = true;
			Assert.Equal(20f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Animal, s));
			Assert.Equal(5f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Insect, s));
			Assert.Equal(30f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Humanlike, s));
			Assert.Equal(0f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Mechanoid, s));
			Assert.Equal(15f, AllowDeadAnimalsMapComponent.GetMassThresholdForCategory(CorpseCategory.Entity, s));
		}

		[Theory]
		[InlineData(10, 10, 5f, true)]   // exact cell
		[InlineData(13, 14, 5f, true)]   // distance 5 (3-4-5 triangle)
		[InlineData(14, 14, 5f, false)]  // distance sqrt(32) > 5
		[InlineData(100, 100, 0f, true)] // 0 = unlimited
		public void IsWithinDistanceOfAnyCell_RespectsRadius(int x, int z, float maxDist, bool expected)
		{
			var homeCells = new[] { new IntVec3(10, 0, 10) };
			Assert.Equal(expected, AllowDeadAnimalsMapComponent.IsWithinDistanceOfAnyCell(new IntVec3(x, 0, z), homeCells, maxDist));
		}

		[Fact]
		public void IsWithinDistanceOfAnyCell_EmptyHomeArea_DoesNotBlock()
		{
			Assert.True(AllowDeadAnimalsMapComponent.IsWithinDistanceOfAnyCell(new IntVec3(50, 0, 50), Array.Empty<IntVec3>(), 10f));
		}

		[Fact]
		public void ShouldProcessCorpse_OutsideAllowedZone_ReturnsFalse()
		{
			Assert.False(AllowDeadAnimalsMapComponent.ShouldProcessCorpse(
				false, true, false, false, RotStage.Fresh, 5000, 0, true, 50f, 10f,
				isInAllowedZone: false));
		}

		// ============================================================
		// 4. Settings validation, Reset, formatting & real Scribe XML round-trip
		// ============================================================

		[Theory]
		[InlineData(0f, 0f)]
		[InlineData(10f, 10f)]
		[InlineData(10000f, 10000f)]
		[InlineData(1e7f, 10000f)] // rescues the infamous "1E+07" stuck value from Steam comments
		[InlineData(-5f, 10f)]
		[InlineData(float.NaN, 10f)]
		[InlineData(float.PositiveInfinity, 10f)]
		[InlineData(float.NegativeInfinity, 10f)]
		public void SanitizeMassThreshold_ClampsAndRecoversInvalidValues(float input, float expected)
		{
			Assert.Equal(expected, AllowDeadAnimalsModSettings.SanitizeMassThreshold(input));
		}

		[Fact]
		public void FormatMassThreshold_NeverUsesScientificNotationInValidRange()
		{
			Assert.Equal("0", AllowDeadAnimalsMod.FormatMassThreshold(0f));
			Assert.Equal("10", AllowDeadAnimalsMod.FormatMassThreshold(10f));
			Assert.Equal("10000", AllowDeadAnimalsMod.FormatMassThreshold(10000f));
			Assert.DoesNotContain("E", AllowDeadAnimalsMod.FormatMassThreshold(10000f), StringComparison.OrdinalIgnoreCase);
		}

		[Fact]
		public void Settings_Reset_RestoresAllDefaults()
		{
			var s = new AllowDeadAnimalsModSettings
			{
				allow = false,
				allowAnimal = false,
				allowInsect = true,
				allowHumanlike = true,
				allowMechanoid = true,
				allowEntity = true,
				notify = false,
				mass_threshold = 999f
			};

			s.Reset();

			Assert.True(s.allow);
			Assert.True(s.allowAnimal);
			Assert.False(s.allowInsect);
			Assert.False(s.allowHumanlike);
			Assert.False(s.allowMechanoid);
			Assert.False(s.allowEntity);
			Assert.True(s.notify);
			Assert.Equal(AllowDeadAnimalsModSettings.DefaultMassThreshold, s.mass_threshold);
		}

		[Fact]
		public void Settings_RealScribeRoundTrip_PersistsAllFieldsAndRescues1E07()
		{
			EnsurePrefsInitialized();
			string tmpFile = Path.Combine(Path.GetTempPath(), $"ada_settings_{Guid.NewGuid():N}.xml");
			try
			{
				// Save custom settings with broken 1E+07 mass_threshold
				var saved = new AllowDeadAnimalsModSettings
				{
					allow = true,
					allowAnimal = false,
					allowInsect = true,
					allowHumanlike = true,
					allowMechanoid = true,
					allowEntity = true,
					notify = false,
					mass_threshold = 1e7f
				};

				Scribe.saver.InitSaving(tmpFile, "ModSettings");
				saved.ExposeData();
				Scribe.saver.FinalizeSaving();

				// Simulate an existing user config file containing 1E+07 on disk
				string xml = File.ReadAllText(tmpFile).Replace("<mass_threshold>10000000</mass_threshold>", "<mass_threshold>1E+07</mass_threshold>");
				Assert.Contains("<mass_threshold>1E+07</mass_threshold>", xml);
				File.WriteAllText(tmpFile, xml);

				var loaded = new AllowDeadAnimalsModSettings();
				Scribe.loader.InitLoading(tmpFile);
				loaded.ExposeData();
				Scribe.loader.FinalizeLoading();

				Assert.True(loaded.allow);
				Assert.False(loaded.allowAnimal);
				Assert.True(loaded.allowInsect);
				Assert.True(loaded.allowHumanlike);
				Assert.True(loaded.allowMechanoid);
				Assert.True(loaded.allowEntity);
				Assert.False(loaded.notify);
				Assert.Equal(AllowDeadAnimalsModSettings.MaxMassThreshold, loaded.mass_threshold);
			}
			finally
			{
				if (File.Exists(tmpFile)) File.Delete(tmpFile);
			}
		}

		// ============================================================
		// 5. Packaging, RimWorld 1.7 binary compatibility & Localization
		// ============================================================

		[Fact]
		public void AboutXml_IsValidAndDeclaresRimWorld17Support()
		{
			string path = Path.Combine(ModRoot, "About", "About.xml");
			Assert.True(File.Exists(path), $"Missing {path}");

			var doc = XDocument.Load(path);
			var meta = doc.Element("ModMetaData");
			Assert.NotNull(meta);
			Assert.Equal("AndrewRaphaelLukasik.AllowDeadAnimals", meta!.Element("packageId")?.Value);

			var versions = meta.Element("supportedVersions")!.Elements("li").Select(e => e.Value).ToList();
			Assert.Contains("1.7", versions);
			Assert.Contains("1.6", versions);
		}

		[Fact]
		public void CompiledAssembly17_ExistsCleanlyAndHasNoTaskRunOrUnresolvedRefs()
		{
			string asmDir = Path.Combine(ModRoot, "1.7", "Assemblies");
			Assert.True(Directory.Exists(asmDir));

			var files = Directory.GetFiles(asmDir).Select(Path.GetFileName).ToList();
			Assert.Single(files);
			Assert.Equal("AllowDeadAnimals.dll", files[0]);

			Assembly asm = typeof(AllowDeadAnimalsMapComponent).Assembly;
			// Verify all types and methods resolve cleanly against RimWorld 1.7 Assembly-CSharp & UnityStubs
			foreach (var type in asm.GetTypes())
			{
				foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
				{
					if (!method.IsAbstract && !method.ContainsGenericParameters)
						RuntimeHelpers.PrepareMethod(method.MethodHandle);
				}
			}

			// Regression guard: ensure compiled DLL has no System.Threading.Tasks references (no Task.Run)
			using var fs = File.OpenRead(Path.Combine(asmDir, "AllowDeadAnimals.dll"));
			using var pe = new PEReader(fs);
			var md = pe.GetMetadataReader();
			var referencedTypeNamespaces = md.TypeReferences
				.Select(h => md.GetString(md.GetTypeReference(h).Namespace))
				.ToList();
			Assert.DoesNotContain(referencedTypeNamespaces, ns => ns.StartsWith("System.Threading.Tasks", StringComparison.Ordinal));
		}

		[Fact]
		public void Languages17_Matches16AndAllXmlFilesContainValidFreshCarrionSpottedKey()
		{
			string lang16 = Path.Combine(ModRoot, "1.6", "Languages");
			string lang17 = Path.Combine(ModRoot, "1.7", "Languages");
			Assert.True(Directory.Exists(lang17), "Missing 1.7/Languages directory!");

			var dirs16 = Directory.GetDirectories(lang16).Select(Path.GetFileName).OrderBy(x => x).ToList();
			var dirs17 = Directory.GetDirectories(lang17).Select(Path.GetFileName).OrderBy(x => x).ToList();
			Assert.Equal(dirs16, dirs17);
			Assert.Contains("English", dirs17);

			foreach (var langDir in Directory.GetDirectories(lang17))
			{
				string msgPath = Path.Combine(langDir, "Keyed", "Messages.xml");
				Assert.True(File.Exists(msgPath), $"Missing {msgPath}");

				var doc = XDocument.Load(msgPath);
				string text = doc.Root?.Element("FreshCarrionSpotted")?.Value;
				Assert.False(string.IsNullOrWhiteSpace(text), $"Empty FreshCarrionSpotted in {msgPath}");
				Assert.Contains("{0}", text);
			}
		}
	}
}

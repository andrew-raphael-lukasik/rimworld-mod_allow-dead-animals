using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace AllowDeadAnimals
{
	internal enum CorpseCategory
	{
		None,
		Animal,
		Insect,
		Humanlike,
		Mechanoid,
		Entity
	}

	public class AllowDeadAnimalsMapComponent : MapComponent
	{
		internal const int k_ticks_threshold = 1000;
		internal const int k_death_age_threshold = k_ticks_threshold * 2;
		int _ticks = 0;

		/// <remarks> A HashSet to list corpses that were allowed already so we don't do that again. </remarks>
		HashSet<Corpse> _allowedAlready;

		/// <remarks> In-memory set of corpses previously seen as allowed, so manual first-time forbidding is respected. </remarks>
		HashSet<Corpse> _seenAllowed;

		AllowDeadAnimalsModSettings _settings = null;
		TickManager _tickManager = null;

		public AllowDeadAnimalsMapComponent ( Map map )
			: base(map)
		{
			_settings = LoadedModManager
				.GetMod<AllowDeadAnimalsMod>()
				.GetSettings<AllowDeadAnimalsModSettings>();
			_allowedAlready = new HashSet<Corpse>();
			_seenAllowed = new HashSet<Corpse>();
			_tickManager = Find.TickManager;
		}

		public override void MapComponentTick ()
		{
			if( AdvanceTick(ref _ticks) )
				AllowFreshAnimalCorpses();
		}

		internal static bool AdvanceTick ( ref int ticks )
		{
			if( ++ticks >= k_ticks_threshold )
			{
				ticks = 0;
				return true;
			}
			return false;
		}

		internal static CorpseCategory ClassifyRace (
			bool isAnimal ,
			bool isInsect ,
			bool isHumanlike ,
			bool isMechanoid ,
			bool isAnomalyEntity )
		{
			if( isAnomalyEntity )
				return CorpseCategory.Entity;
			if( isInsect )
				return CorpseCategory.Insect;
			if( isMechanoid )
				return CorpseCategory.Mechanoid;
			if( isHumanlike )
				return CorpseCategory.Humanlike;
			if( isAnimal )
				return CorpseCategory.Animal;
			return CorpseCategory.None;
		}

		internal static bool IsCategoryEnabled ( CorpseCategory category , AllowDeadAnimalsModSettings settings )
		{
			switch( category )
			{
				case CorpseCategory.Animal:    return settings.allowAnimal;
				case CorpseCategory.Insect:    return settings.allowInsect;
				case CorpseCategory.Humanlike: return settings.allowHumanlike;
				case CorpseCategory.Mechanoid: return settings.allowMechanoid;
				case CorpseCategory.Entity:    return settings.allowEntity;
				default:                       return false;
			}
		}

		internal static float GetMassThresholdForCategory ( CorpseCategory category , AllowDeadAnimalsModSettings settings )
		{
			if( !settings.usePerCategoryMassThreshold )
				return settings.mass_threshold;

			switch( category )
			{
				case CorpseCategory.Animal:    return settings.mass_threshold;
				case CorpseCategory.Insect:    return settings.massThresholdInsect;
				case CorpseCategory.Humanlike: return settings.massThresholdHumanlike;
				case CorpseCategory.Mechanoid: return settings.massThresholdMechanoid;
				case CorpseCategory.Entity:    return settings.massThresholdEntity;
				default:                       return settings.mass_threshold;
			}
		}

		internal static bool MatchesRaceFilter (
			bool isAnimal ,
			bool isInsect ,
			bool isHumanlike ,
			bool isMechanoid ,
			bool isAnomalyEntity ,
			AllowDeadAnimalsModSettings settings )
		{
			return IsCategoryEnabled(ClassifyRace(isAnimal, isInsect, isHumanlike, isMechanoid, isAnomalyEntity), settings);
		}

		internal static bool IsWithinDistanceOfAnyCell ( IntVec3 position , IEnumerable<IntVec3> cells , float maxDistance )
		{
			if( maxDistance <= 0f )
				return true;

			float maxDistSq = maxDistance * maxDistance;
			bool anyCell = false;
			foreach( IntVec3 cell in cells )
			{
				anyCell = true;
				int dx = position.x - cell.x;
				int dz = position.z - cell.z;
				if( dx * dx + dz * dz <= maxDistSq )
					return true;
			}

			// If Home area has no cells yet, don't block auto-allowing
			return !anyCell;
		}

		internal static bool ShouldProcessCorpse (
			bool isDestroyed ,
			bool isForbidden ,
			bool isFogged ,
			bool isAlreadyAllowed ,
			RotStage rotStage ,
			int ticksGame ,
			int timeOfDeath ,
			bool matchesRace ,
			float mass ,
			float massThreshold ,
			bool isColonyOwned = false ,
			bool ignoreColonyOwned = false ,
			bool isInAllowedZone = true )
		{
			return !isDestroyed
				&& isForbidden
				&& !isFogged
				&& !isAlreadyAllowed
				&& (!ignoreColonyOwned || !isColonyOwned)
				&& isInAllowedZone
				&& rotStage == RotStage.Fresh
				&& ticksGame - timeOfDeath > k_death_age_threshold
				&& matchesRace
				&& (massThreshold <= 0f || mass >= massThreshold);
		}

		internal static void ProcessCorpses<TSource, TCorpse> (
			IReadOnlyList<TSource> items ,
			HashSet<TCorpse> allowedAlready ,
			AllowDeadAnimalsModSettings settings ,
			Func<TSource, TCorpse> tryExtract ,
			Func<TCorpse, bool> shouldProcess ,
			Action<TCorpse> allowAction ,
			Action<TCorpse> notifyAction ,
			bool hostileThreatPresent = false ,
			HashSet<TCorpse> seenAllowed = null ,
			Func<TCorpse, bool> isForbidden = null ,
			Predicate<TCorpse> shouldPrune = null ) where TCorpse : class
		{
			bool allow = settings.allow;
			bool notify = settings.notify;
			if( !allow && !notify ) return;// lets not fill _allowedAlready for nothing
			if( settings.pauseDuringCombat && hostileThreatPresent ) return;

			if( seenAllowed != null && shouldPrune != null )
				seenAllowed.RemoveWhere(shouldPrune);

			for( int i=0 ; i<items.Count ; i++ )
			{
				TCorpse corpse = tryExtract(items[i]);
				if( corpse == null )
					continue;

				// Track corpses seen as allowed so a single manual forbid is respected immediately
				if( seenAllowed != null && isForbidden != null )
				{
					if( !isForbidden(corpse) )
					{
						seenAllowed.Add(corpse);
						continue;
					}
					if( seenAllowed.Remove(corpse) )
					{
						allowedAlready.Add(corpse);
						continue;
					}
				}

				if( shouldProcess(corpse) )
				{
					allowedAlready.Add(corpse);

					if( allow )
						allowAction(corpse);

					if( notify )
						notifyAction(corpse);
				}
			}
		}

		bool IsInAllowedZone ( IntVec3 position )
		{
			if( _settings.onlyInHomeArea )
			{
				Area home = map.areaManager?.Home;
				if( home != null && !home[position] )
					return false;
			}

			if( !string.IsNullOrWhiteSpace(_settings.restrictedAreaName) )
			{
				Area named = map.areaManager?.GetLabeled(_settings.restrictedAreaName.Trim());
				if( named != null && !named[position] )
					return false;
			}

			if( _settings.maxDistanceFromHome > 0f )
			{
				Area home = map.areaManager?.Home;
				if( home != null && !IsWithinDistanceOfAnyCell(position, home.ActiveCells, _settings.maxDistanceFromHome) )
					return false;
			}

			return true;
		}

		void AllowFreshAnimalCorpses ()
		{
			if( !_settings.allow && !_settings.notify ) return;

			bool hostileThreat = _settings.pauseDuringCombat && GenHostility.AnyHostileActiveThreatToPlayer(map);
			if( hostileThreat ) return;

			Faction playerFaction = Faction.OfPlayer;
			int ticksGame = _tickManager.TicksGame;

			var list = map.listerThings.ThingsInGroup( ThingRequestGroup.Corpse );
			ProcessCorpses(
				items: list ,
				allowedAlready: _allowedAlready ,
				settings: _settings ,
				tryExtract: thing => thing as Corpse ,
				shouldProcess: corpse =>
				{
					if( !(corpse.InnerPawn?.RaceProps is RaceProperties raceProps) )
						return false;

					CorpseCategory category = ClassifyRace(
						isAnimal: raceProps.Animal ,
						isInsect: raceProps.Insect ,
						isHumanlike: raceProps.Humanlike ,
						isMechanoid: raceProps.IsMechanoid ,
						isAnomalyEntity: raceProps.IsAnomalyEntity
					);

					bool matchesRace = IsCategoryEnabled(category, _settings);
					float massThreshold = GetMassThresholdForCategory(category, _settings);

					return ShouldProcessCorpse(
						isDestroyed: corpse.Destroyed ,
						isForbidden: corpse.IsForbidden(playerFaction) ,
						isFogged: corpse.Fogged() ,
						isAlreadyAllowed: _allowedAlready.Contains(corpse) ,
						rotStage: corpse.GetRotStage() ,
						ticksGame: ticksGame ,
						timeOfDeath: corpse.timeOfDeath ,
						matchesRace: matchesRace ,
						mass: corpse.GetStatValue(StatDefOf.Mass) ,
						massThreshold: massThreshold ,
						isColonyOwned: corpse.InnerPawn.Faction == playerFaction ,
						ignoreColonyOwned: _settings.ignoreColonyOwned ,
						isInAllowedZone: IsInAllowedZone(corpse.Position)
					);
				} ,
				allowAction: corpse => corpse.SetForbidden( false , warnOnFail:false ) ,
				notifyAction: corpse => Messages.Message( text:"FreshCarrionSpotted".Translate((NamedArgument)corpse.LabelShort) , lookTargets:corpse , def:MessageTypeDefOf.NeutralEvent ) ,
				hostileThreatPresent: hostileThreat ,
				seenAllowed: _seenAllowed ,
				isForbidden: corpse => corpse.IsForbidden(playerFaction) ,
				shouldPrune: c => c == null || c.Destroyed || !c.Spawned
			);
		}

		public override void ExposeData ()
		{
			_allowedAlready?.RemoveWhere( c => c == null || c.Destroyed );
			Scribe_Collections.Look( ref _allowedAlready , false , nameof(_allowedAlready) , LookMode.Reference );
			if( _allowedAlready == null )
				_allowedAlready = new HashSet<Corpse>();
			if( _seenAllowed == null )
				_seenAllowed = new HashSet<Corpse>();
			base.ExposeData();
		}

	}
}

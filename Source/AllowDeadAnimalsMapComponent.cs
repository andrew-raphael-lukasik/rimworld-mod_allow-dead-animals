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

	internal struct PendingEntry<T> where T : class
	{
		public T Item;
		public int ReadyTick;

		public PendingEntry ( T item , int readyTick )
		{
			Item = item;
			ReadyTick = readyTick;
		}
	}

	public class AllowDeadAnimalsMapComponent : MapComponent
	{
		internal const int k_ticks_threshold = 1000;
		internal const int k_death_age_threshold = k_ticks_threshold * 2;
		internal const int k_combat_recheck_ticks = 250;

		/// <remarks> Corpses that were already processed so they won't be re-allowed on reload. </remarks>
		HashSet<Corpse> _allowedAlready;

		/// <remarks> Event-driven pending queue: only newly spawned/unfogged corpses wait here. </remarks>
		readonly List<PendingEntry<Corpse>> _pending = new List<PendingEntry<Corpse>>();
		readonly HashSet<Corpse> _pendingSet = new HashSet<Corpse>();
		List<Corpse> _pendingScribe;
		int _nextReadyTick = int.MaxValue;
		bool _initializedOnMap = false;
		bool _subscribed = false;

		AllowDeadAnimalsModSettings _settings = null;
		TickManager _tickManager = null;

		public AllowDeadAnimalsMapComponent ( Map map )
			: base(map)
		{
			_settings = LoadedModManager
				.GetMod<AllowDeadAnimalsMod>()
				.GetSettings<AllowDeadAnimalsModSettings>();
			_allowedAlready = new HashSet<Corpse>();
			_tickManager = Find.TickManager;
		}

		public override void FinalizeInit ()
		{
			base.FinalizeInit();

			if( !_subscribed && map?.events != null )
			{
				map.events.ThingSpawned += OnThingSpawned;
				map.events.ThingDespawned += OnThingDespawned;
				map.events.CellFogChanged += OnCellFogChanged;
				_subscribed = true;
			}

			int ticksGame = _tickManager?.TicksGame ?? 0;

			// Restore any pending corpses saved across reload
			if( _pendingScribe != null )
			{
				for( int i=0 ; i<_pendingScribe.Count ; i++ )
				{
					Corpse c = _pendingScribe[i];
					if( c != null && !c.Destroyed && c.Spawned )
						EnqueuePending(c, Math.Max(ticksGame, c.timeOfDeath + k_death_age_threshold + 1));
				}
				_pendingScribe = null;
			}

			// One-time scan when the mod is first introduced to a map (new game or added mid-save)
			if( !_initializedOnMap )
			{
				_initializedOnMap = true;
				var existing = map?.listerThings?.ThingsInGroup( ThingRequestGroup.Corpse );
				if( existing != null )
				{
					Faction playerFaction = Faction.OfPlayer;
					for( int i=0 ; i<existing.Count ; i++ )
					{
						if( existing[i] is Corpse corpse
							&& !corpse.Destroyed
							&& corpse.IsForbidden(playerFaction)
							&& !corpse.Fogged()
							&& !_allowedAlready.Contains(corpse) )
						{
							EnqueuePending(corpse, Math.Max(ticksGame, corpse.timeOfDeath + k_death_age_threshold + 1));
						}
					}
				}
			}
		}

		public override void MapRemoved ()
		{
			if( _subscribed && map?.events != null )
			{
				map.events.ThingSpawned -= OnThingSpawned;
				map.events.ThingDespawned -= OnThingDespawned;
				map.events.CellFogChanged -= OnCellFogChanged;
				_subscribed = false;
			}
			_pending.Clear();
			_pendingSet.Clear();
			_nextReadyTick = int.MaxValue;
			base.MapRemoved();
		}

		void OnThingSpawned ( Thing thing )
		{
			if( thing is Corpse corpse && !corpse.Destroyed )
			{
				int ticksGame = _tickManager?.TicksGame ?? 0;
				int readyTick = Math.Max(ticksGame + 1, corpse.timeOfDeath + k_death_age_threshold + 1);
				EnqueuePending(corpse, readyTick);
			}
		}

		void OnThingDespawned ( Thing thing )
		{
			if( thing is Corpse corpse )
			{
				_allowedAlready.Remove(corpse);
				if( _pendingSet.Remove(corpse) )
				{
					for( int i=_pending.Count-1 ; i>=0 ; i-- )
					{
						if( ReferenceEquals(_pending[i].Item, corpse) )
						{
							_pending.RemoveAt(i);
							break;
						}
					}
					if( _pending.Count == 0 )
						_nextReadyTick = int.MaxValue;
				}
			}
		}

		void OnCellFogChanged ( IntVec3 cell , bool fogged )
		{
			if( fogged || map == null )
				return;

			var things = cell.GetThingList(map);
			for( int i=0 ; i<things.Count ; i++ )
			{
				if( things[i] is Corpse corpse && !corpse.Destroyed )
					OnThingSpawned(corpse);
			}
		}

		void EnqueuePending ( Corpse corpse , int readyTick )
		{
			if( _pendingSet.Add(corpse) )
			{
				_pending.Add(new PendingEntry<Corpse>(corpse, readyTick));
				if( readyTick < _nextReadyTick )
					_nextReadyTick = readyTick;
			}
		}

		public override void MapComponentTick ()
		{
			// Fast path: 0 iterations when nothing is waiting
			if( _pending.Count == 0 )
				return;

			int ticksGame = _tickManager.TicksGame;
			if( ticksGame < _nextReadyTick )
				return;

			if( !_settings.allow && !_settings.notify )
			{
				_nextReadyTick = ticksGame + k_combat_recheck_ticks;
				return;
			}

			if( _settings.pauseDuringCombat && GenHostility.AnyHostileActiveThreatToPlayer(map) )
			{
				_nextReadyTick = ticksGame + k_combat_recheck_ticks;
				return;
			}

			Faction playerFaction = Faction.OfPlayer;
			_nextReadyTick = ProcessPendingQueue(
				pending: _pending ,
				pendingSet: _pendingSet ,
				allowedAlready: _allowedAlready ,
				ticksGame: ticksGame ,
				settings: _settings ,
				shouldProcess: corpse => EvaluateCorpseLazy(corpse, playerFaction, ticksGame) ,
				allowAction: corpse => corpse.SetForbidden( false , warnOnFail:false ) ,
				notifyAction: corpse => Messages.Message( text:"FreshCarrionSpotted".Translate((NamedArgument)corpse.LabelShort) , lookTargets:corpse , def:MessageTypeDefOf.NeutralEvent )
			);
		}

		bool EvaluateCorpseLazy ( Corpse corpse , Faction playerFaction , int ticksGame )
		{
			// Cheap O(1) checks first
			if( corpse == null
				|| corpse.Destroyed
				|| !corpse.Spawned
				|| !corpse.IsForbidden(playerFaction)
				|| corpse.Fogged()
				|| _allowedAlready.Contains(corpse) )
				return false;

			if( corpse.GetRotStage() != RotStage.Fresh )
				return false;

			if( ticksGame - corpse.timeOfDeath <= k_death_age_threshold )
				return false;

			if( !(corpse.InnerPawn?.RaceProps is RaceProperties raceProps) )
				return false;

			if( _settings.ignoreColonyOwned && corpse.InnerPawn.Faction == playerFaction )
				return false;

			CorpseCategory category = ClassifyRace(
				isAnimal: raceProps.Animal ,
				isInsect: raceProps.Insect ,
				isHumanlike: raceProps.Humanlike ,
				isMechanoid: raceProps.IsMechanoid ,
				isAnomalyEntity: raceProps.IsAnomalyEntity
			);

			if( !IsCategoryEnabled(category, _settings) )
				return false;

			// Expensive checks LAST (StatWorker mass calculation & zone/distance check)
			float massThreshold = GetMassThresholdForCategory(category, _settings);
			if( massThreshold > 0f && corpse.GetStatValue(StatDefOf.Mass) < massThreshold )
				return false;

			if( !IsInAllowedZone(corpse.Position) )
				return false;

			return true;
		}

		internal static int ProcessPendingQueue<T> (
			List<PendingEntry<T>> pending ,
			HashSet<T> pendingSet ,
			HashSet<T> allowedAlready ,
			int ticksGame ,
			AllowDeadAnimalsModSettings settings ,
			Func<T, bool> shouldProcess ,
			Action<T> allowAction ,
			Action<T> notifyAction ,
			bool hostileThreatPresent = false ) where T : class
		{
			bool allow = settings.allow;
			bool notify = settings.notify;
			if( (!allow && !notify) || (settings.pauseDuringCombat && hostileThreatPresent) )
				return ticksGame + k_combat_recheck_ticks;

			int nextReady = int.MaxValue;
			for( int i=pending.Count-1 ; i>=0 ; i-- )
			{
				PendingEntry<T> entry = pending[i];
				if( entry.ReadyTick > ticksGame )
				{
					if( entry.ReadyTick < nextReady )
						nextReady = entry.ReadyTick;
					continue;
				}

				pending.RemoveAt(i);
				pendingSet.Remove(entry.Item);

				if( entry.Item != null && shouldProcess(entry.Item) )
				{
					allowedAlready.Add(entry.Item);

					if( allow )
						allowAction(entry.Item);

					if( notify )
						notifyAction(entry.Item);
				}
			}

			return nextReady;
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

		public override void ExposeData ()
		{
			if( Scribe.mode == LoadSaveMode.Saving )
			{
				_allowedAlready?.RemoveWhere( c => c == null || c.Destroyed );
				_pendingScribe = new List<Corpse>(_pending.Count);
				for( int i=0 ; i<_pending.Count ; i++ )
				{
					Corpse c = _pending[i].Item;
					if( c != null && !c.Destroyed )
						_pendingScribe.Add(c);
				}
			}

			Scribe_Values.Look( ref _initializedOnMap , nameof(_initializedOnMap) , defaultValue:false );
			Scribe_Collections.Look( ref _allowedAlready , false , nameof(_allowedAlready) , LookMode.Reference );
			Scribe_Collections.Look( ref _pendingScribe , nameof(_pendingScribe) , LookMode.Reference );

			if( _allowedAlready == null )
				_allowedAlready = new HashSet<Corpse>();

			if( Scribe.mode == LoadSaveMode.Saving )
				_pendingScribe = null;

			base.ExposeData();
		}

	}
}

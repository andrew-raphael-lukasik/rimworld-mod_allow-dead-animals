using System;
using System.Collections.Generic;
using Verse;
using RimWorld;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsMapComponent : MapComponent
	{
		internal const int k_ticks_threshold = 1000;
		internal const int k_death_age_threshold = k_ticks_threshold * 2;
		int _ticks = 0;

		/// <remarks> A HashSet to list corpses that were allowed already so we don't do that again. </remarks>
		HashSet<Corpse> _allowedAlready;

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

		internal static bool MatchesRaceFilter (
			bool isAnimal ,
			bool isInsect ,
			bool isHumanlike ,
			bool isMechanoid ,
			bool isAnomalyEntity ,
			AllowDeadAnimalsModSettings settings )
		{
			if( isAnomalyEntity )
				return settings.allowEntity;
			if( isInsect )
				return settings.allowInsect;
			if( isMechanoid )
				return settings.allowMechanoid;
			if( isHumanlike )
				return settings.allowHumanlike;
			if( isAnimal )
				return settings.allowAnimal;
			return false;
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
			bool ignoreColonyOwned = false )
		{
			return !isDestroyed
				&& isForbidden
				&& !isFogged
				&& !isAlreadyAllowed
				&& (!ignoreColonyOwned || !isColonyOwned)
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
			bool hostileThreatPresent = false ) where TCorpse : class
		{
			bool allow = settings.allow;
			bool notify = settings.notify;
			if( !allow && !notify ) return;// lets not fill _allowedAlready for nothing
			if( settings.pauseDuringCombat && hostileThreatPresent ) return;

			for( int i=0 ; i<items.Count ; i++ )
			{
				TCorpse corpse = tryExtract(items[i]);
				if( corpse != null && shouldProcess(corpse) )
				{
					allowedAlready.Add(corpse);

					if( allow )
						allowAction(corpse);

					if( notify )
						notifyAction(corpse);
				}
			}
		}

		void AllowFreshAnimalCorpses ()
		{
			if( !_settings.allow && !_settings.notify ) return;

			bool hostileThreat = _settings.pauseDuringCombat && GenHostility.AnyHostileActiveThreatToPlayer(map);
			if( hostileThreat ) return;

			Faction playerFaction = Faction.OfPlayer;
			float massThreshold = _settings.mass_threshold;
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

					bool matchesRace = MatchesRaceFilter(
						isAnimal: raceProps.Animal ,
						isInsect: raceProps.Insect ,
						isHumanlike: raceProps.Humanlike ,
						isMechanoid: raceProps.IsMechanoid ,
						isAnomalyEntity: raceProps.IsAnomalyEntity ,
						settings: _settings
					);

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
						ignoreColonyOwned: _settings.ignoreColonyOwned
					);
				} ,
				allowAction: corpse => corpse.SetForbidden( false , warnOnFail:false ) ,
				notifyAction: corpse => Messages.Message( text:"FreshCarrionSpotted".Translate((NamedArgument)corpse.LabelShort) , lookTargets:corpse , def:MessageTypeDefOf.NeutralEvent ) ,
				hostileThreatPresent: hostileThreat
			);
		}

		public override void ExposeData ()
		{
			_allowedAlready?.RemoveWhere( c => c == null || c.Destroyed );
			Scribe_Collections.Look( ref _allowedAlready , false , nameof(_allowedAlready) , LookMode.Reference );
			if( _allowedAlready == null )
				_allowedAlready = new HashSet<Corpse>();
			base.ExposeData();
		}

	}
}

using System.Collections.Generic;
using Verse;
using RimWorld;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsMapComponent : MapComponent
	{
		const int k_ticks_threshold = 1000;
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
			if( ++_ticks >= k_ticks_threshold )
			{
				AllowFreshAnimalCorpses();
				_ticks = 0;
			}
		}

		bool MatchesRaceFilter ( RaceProperties raceProps )
		{
			if( raceProps.IsAnomalyEntity )
				return _settings.allowEntity;
			if( raceProps.Insect )
				return _settings.allowInsect;
			if( raceProps.IsMechanoid )
				return _settings.allowMechanoid;
			if( raceProps.Humanlike )
				return _settings.allowHumanlike;
			if( raceProps.Animal )
				return _settings.allowAnimal;
			return false;
		}

		void AllowFreshAnimalCorpses ()
		{
			Faction playerFaction = Faction.OfPlayer;
			float massThreshold = _settings.mass_threshold;
			int ticksGame = _tickManager.TicksGame;
			
			bool allow = _settings.allow;
			bool notify = _settings.notify;

			if( !allow && !notify ) return;// lets not fill _allowedAlready for nothing

			var list = map.listerThings.ThingsInGroup( ThingRequestGroup.Corpse );
			for( int i=0 ; i<list.Count ; i++ )
			{
				if(
						list[i] is Corpse corpse
					&&	!corpse.Destroyed
					&&	corpse.IsForbidden(playerFaction)
					&&	!corpse.Fogged()
					&&	!_allowedAlready.Contains(corpse)

					// make sure it's fresh one:
					&&	corpse.GetRotStage()==RotStage.Fresh

					// make sure corpse is not too fresh (so fresh that is still being eaten by it's predator):
					&&	ticksGame-corpse.timeOfDeath > k_ticks_threshold*2

					&&	corpse.InnerPawn?.RaceProps is RaceProperties raceProps
					&&	MatchesRaceFilter(raceProps)

					// filter by mass threshold:
					&&	(massThreshold <= 0f || corpse.GetStatValue(StatDefOf.Mass) >= massThreshold)
				)
				{
					_allowedAlready.Add( corpse );

					if( allow )
						corpse.SetForbidden( false , warnOnFail:false );

					if( notify )
						Messages.Message( text:"FreshCarrionSpotted".Translate((NamedArgument)corpse.LabelShort) , lookTargets:corpse , def:MessageTypeDefOf.NeutralEvent );
				}
			}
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

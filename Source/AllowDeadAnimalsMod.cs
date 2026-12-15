using UnityEngine;
using Verse;
using RimWorld;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsMod : Mod
	{

		AllowDeadAnimalsModSettings _settings;
		string _massThresholdBuffer;

		public AllowDeadAnimalsMod ( ModContentPack content )
			: base( content )
			=> this._settings = GetSettings<AllowDeadAnimalsModSettings>();

		public override string SettingsCategory () => "Allow Dead Animals";

		internal static string FormatMassThreshold ( float value ) => value.ToString("0.##");

		public override void DoSettingsWindowContents ( Rect rect )
		{
			if( _massThresholdBuffer == null )
				_massThresholdBuffer = FormatMassThreshold(_settings.mass_threshold);

			var listing = new Listing_Standard();
			listing.Begin(rect);
			{
				listing.CheckboxLabeled( "Allow" , ref _settings.allow , "Is auto-allow enabled?" );
				listing.CheckboxLabeled( "Notify" , ref _settings.notify , "Are notifications enabled?" );
				listing.CheckboxLabeled( "Pause while enemies are on the map" , ref _settings.pauseDuringCombat , "Temporarily pause auto-allowing while active hostile threats are present on the map." );
				listing.CheckboxLabeled( "Ignore colony-owned corpses" , ref _settings.ignoreColonyOwned , "Do not auto-allow dead colony pets or colonists." );

				var section = listing.BeginSection(24*5);
					section.CheckboxLabeled( "Animal" , ref _settings.allowAnimal );
					section.CheckboxLabeled( "Insect" , ref _settings.allowInsect );
					section.CheckboxLabeled( "Humanlike" , ref _settings.allowHumanlike );
					section.CheckboxLabeled( "Mechanoid" , ref _settings.allowMechanoid );
					section.CheckboxLabeled( "Entity (Anomaly)" , ref _settings.allowEntity );
				listing.EndSection( section );

				listing.Gap(6f);
				listing.TextFieldNumericLabeled(
					"Ignore corpses lighter than (kg):" ,
					ref _settings.mass_threshold ,
					ref _massThresholdBuffer ,
					min: 0f ,
					max: AllowDeadAnimalsModSettings.MaxMassThreshold
				);
				listing.Label( "Set to 0 to allow corpses of any weight." );

				listing.Gap(12f);
				if( listing.ButtonText("Reset to defaults") )
				{
					_settings.Reset();
					_massThresholdBuffer = FormatMassThreshold(_settings.mass_threshold);
				}
			}
			listing.End();
			base.DoSettingsWindowContents(rect);
		}

	}
}

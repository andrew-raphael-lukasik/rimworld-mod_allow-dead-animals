using UnityEngine;
using Verse;
using RimWorld;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsMod : Mod
	{

		AllowDeadAnimalsModSettings _settings;
		Vector2 _scrollPosition;
		string _massThresholdBuffer;
		string _massInsectBuffer;
		string _massHumanlikeBuffer;
		string _massMechanoidBuffer;
		string _massEntityBuffer;
		string _maxDistanceBuffer;

		public AllowDeadAnimalsMod ( ModContentPack content )
			: base( content )
			=> this._settings = GetSettings<AllowDeadAnimalsModSettings>();

		public override string SettingsCategory () => "Allow Dead Animals";

		internal static string FormatMassThreshold ( float value ) => value.ToString("0.##");

		void SyncBuffers ()
		{
			_massThresholdBuffer = FormatMassThreshold(_settings.mass_threshold);
			_massInsectBuffer = FormatMassThreshold(_settings.massThresholdInsect);
			_massHumanlikeBuffer = FormatMassThreshold(_settings.massThresholdHumanlike);
			_massMechanoidBuffer = FormatMassThreshold(_settings.massThresholdMechanoid);
			_massEntityBuffer = FormatMassThreshold(_settings.massThresholdEntity);
			_maxDistanceBuffer = FormatMassThreshold(_settings.maxDistanceFromHome);
		}

		public override void DoSettingsWindowContents ( Rect rect )
		{
			if( _massThresholdBuffer == null )
				SyncBuffers();

			float viewHeight = _settings.usePerCategoryMassThreshold ? 660f : 540f;
			Rect viewRect = new Rect(0f, 0f, rect.width - 16f, Mathf.Max(rect.height, viewHeight));

			Widgets.BeginScrollView(rect, ref _scrollPosition, viewRect);
			{
				var listing = new Listing_Standard();
				listing.Begin(viewRect);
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
					listing.CheckboxLabeled( "Use separate mass threshold per category" , ref _settings.usePerCategoryMassThreshold , "Set a different minimum mass (kg) for each corpse category." );

					if( !_settings.usePerCategoryMassThreshold )
					{
						listing.TextFieldNumericLabeled(
							"Ignore corpses lighter than (kg):" ,
							ref _settings.mass_threshold ,
							ref _massThresholdBuffer ,
							min: 0f ,
							max: AllowDeadAnimalsModSettings.MaxMassThreshold
						);
					}
					else
					{
						listing.TextFieldNumericLabeled( "Animal min mass (kg):" , ref _settings.mass_threshold , ref _massThresholdBuffer , 0f , AllowDeadAnimalsModSettings.MaxMassThreshold );
						listing.TextFieldNumericLabeled( "Insect min mass (kg):" , ref _settings.massThresholdInsect , ref _massInsectBuffer , 0f , AllowDeadAnimalsModSettings.MaxMassThreshold );
						listing.TextFieldNumericLabeled( "Humanlike min mass (kg):" , ref _settings.massThresholdHumanlike , ref _massHumanlikeBuffer , 0f , AllowDeadAnimalsModSettings.MaxMassThreshold );
						listing.TextFieldNumericLabeled( "Mechanoid min mass (kg):" , ref _settings.massThresholdMechanoid , ref _massMechanoidBuffer , 0f , AllowDeadAnimalsModSettings.MaxMassThreshold );
						listing.TextFieldNumericLabeled( "Entity (Anomaly) min mass (kg):" , ref _settings.massThresholdEntity , ref _massEntityBuffer , 0f , AllowDeadAnimalsModSettings.MaxMassThreshold );
					}
					listing.Label( "Set to 0 to allow corpses of any weight." );

					listing.GapLine();
					listing.CheckboxLabeled( "Only inside Home area" , ref _settings.onlyInHomeArea , "Only auto-allow corpses located inside the colony Home area." );
					listing.TextFieldNumericLabeled(
						"Max distance from Home area in cells (0 = unlimited):" ,
						ref _settings.maxDistanceFromHome ,
						ref _maxDistanceBuffer ,
						min: 0f ,
						max: AllowDeadAnimalsModSettings.MaxDistanceCells
					);
					_settings.restrictedAreaName = listing.TextEntryLabeled( "Restrict to Allowed Area name (blank = anywhere):" , _settings.restrictedAreaName ?? "" );

					listing.Gap(12f);
					if( listing.ButtonText("Reset to defaults") )
					{
						_settings.Reset();
						SyncBuffers();
					}
				}
				listing.End();
			}
			Widgets.EndScrollView();
			base.DoSettingsWindowContents(rect);
		}

	}
}

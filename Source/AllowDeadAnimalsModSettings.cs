using Verse;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsModSettings : ModSettings
	{
		public const float DefaultMassThreshold = 10f;
		public const float MaxMassThreshold = 10000f;
		public const float MaxDistanceCells = 1000f;

		public bool allow = true;
		public bool allowAnimal = true;
		public bool allowInsect = false;
		public bool allowHumanlike = false;
		public bool allowMechanoid = false;
		public bool allowEntity = false;
		public bool notify = true;
		public bool pauseDuringCombat = false;
		public bool ignoreColonyOwned = false;
		public float mass_threshold = DefaultMassThreshold;
		public bool usePerCategoryMassThreshold = false;
		public float massThresholdInsect = 0f;
		public float massThresholdHumanlike = 0f;
		public float massThresholdMechanoid = 0f;
		public float massThresholdEntity = 0f;
		public bool onlyInHomeArea = false;
		public string restrictedAreaName = "";
		public float maxDistanceFromHome = 0f;

		public void Reset ()
		{
			allow = true;
			allowAnimal = true;
			allowInsect = false;
			allowHumanlike = false;
			allowMechanoid = false;
			allowEntity = false;
			notify = true;
			pauseDuringCombat = false;
			ignoreColonyOwned = false;
			mass_threshold = DefaultMassThreshold;
			usePerCategoryMassThreshold = false;
			massThresholdInsect = 0f;
			massThresholdHumanlike = 0f;
			massThresholdMechanoid = 0f;
			massThresholdEntity = 0f;
			onlyInHomeArea = false;
			restrictedAreaName = "";
			maxDistanceFromHome = 0f;
		}

		internal static float SanitizeMassThreshold ( float value , float fallback = DefaultMassThreshold )
		{
			if( float.IsNaN(value) || float.IsInfinity(value) || value < 0f )
				return fallback;
			if( value > MaxMassThreshold )
				return MaxMassThreshold;
			return value;
		}

		internal static float SanitizeDistance ( float value )
		{
			if( float.IsNaN(value) || float.IsInfinity(value) || value < 0f )
				return 0f;
			if( value > MaxDistanceCells )
				return MaxDistanceCells;
			return value;
		}

		public override void ExposeData ()
		{
			Scribe_Values.Look(		ref allow ,						nameof(allow) ,						defaultValue:true	);
			Scribe_Values.Look(		ref allowAnimal ,				nameof(allowAnimal) ,				defaultValue:true	);
			Scribe_Values.Look(		ref allowInsect ,				nameof(allowInsect) ,				defaultValue:false	);
			Scribe_Values.Look(		ref allowHumanlike ,			nameof(allowHumanlike) ,			defaultValue:false	);
			Scribe_Values.Look(		ref allowMechanoid ,			nameof(allowMechanoid) ,			defaultValue:false	);
			Scribe_Values.Look(		ref allowEntity ,				nameof(allowEntity) ,				defaultValue:false	);
			Scribe_Values.Look(		ref notify ,					nameof(notify) ,					defaultValue:true	);
			Scribe_Values.Look(		ref pauseDuringCombat ,			nameof(pauseDuringCombat) ,			defaultValue:false	);
			Scribe_Values.Look(		ref ignoreColonyOwned ,			nameof(ignoreColonyOwned) ,			defaultValue:false	);
			Scribe_Values.Look(		ref mass_threshold ,			nameof(mass_threshold) ,			defaultValue:DefaultMassThreshold );
			Scribe_Values.Look(		ref usePerCategoryMassThreshold , nameof(usePerCategoryMassThreshold) , defaultValue:false );
			Scribe_Values.Look(		ref massThresholdInsect ,		nameof(massThresholdInsect) ,		defaultValue:0f		);
			Scribe_Values.Look(		ref massThresholdHumanlike ,	nameof(massThresholdHumanlike) ,	defaultValue:0f		);
			Scribe_Values.Look(		ref massThresholdMechanoid ,	nameof(massThresholdMechanoid) ,	defaultValue:0f		);
			Scribe_Values.Look(		ref massThresholdEntity ,		nameof(massThresholdEntity) ,		defaultValue:0f		);
			Scribe_Values.Look(		ref onlyInHomeArea ,			nameof(onlyInHomeArea) ,			defaultValue:false	);
			Scribe_Values.Look(		ref restrictedAreaName ,		nameof(restrictedAreaName) ,		defaultValue:""		);
			Scribe_Values.Look(		ref maxDistanceFromHome ,		nameof(maxDistanceFromHome) ,		defaultValue:0f		);
			base.ExposeData();

			mass_threshold = SanitizeMassThreshold(mass_threshold, DefaultMassThreshold);
			massThresholdInsect = SanitizeMassThreshold(massThresholdInsect, 0f);
			massThresholdHumanlike = SanitizeMassThreshold(massThresholdHumanlike, 0f);
			massThresholdMechanoid = SanitizeMassThreshold(massThresholdMechanoid, 0f);
			massThresholdEntity = SanitizeMassThreshold(massThresholdEntity, 0f);
			maxDistanceFromHome = SanitizeDistance(maxDistanceFromHome);
			if( restrictedAreaName == null )
				restrictedAreaName = "";
		}

	}
}

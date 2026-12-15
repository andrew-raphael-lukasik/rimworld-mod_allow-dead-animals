using Verse;

namespace AllowDeadAnimals
{
	public class AllowDeadAnimalsModSettings : ModSettings
	{
		public const float DefaultMassThreshold = 10f;
		public const float MaxMassThreshold = 10000f;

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
		}

		internal static float SanitizeMassThreshold ( float value )
		{
			if( float.IsNaN(value) || float.IsInfinity(value) || value < 0f )
				return DefaultMassThreshold;
			if( value > MaxMassThreshold )
				return MaxMassThreshold;
			return value;
		}

		public override void ExposeData ()
		{
			Scribe_Values.Look(		ref allow ,				nameof(allow) ,				defaultValue:true	);
			Scribe_Values.Look(		ref allowAnimal ,		nameof(allowAnimal) ,		defaultValue:true	);
			Scribe_Values.Look(		ref allowInsect ,		nameof(allowInsect) ,		defaultValue:false	);
			Scribe_Values.Look(		ref allowHumanlike ,	nameof(allowHumanlike) ,	defaultValue:false	);
			Scribe_Values.Look(		ref allowMechanoid ,	nameof(allowMechanoid) ,	defaultValue:false	);
			Scribe_Values.Look(		ref allowEntity ,		nameof(allowEntity) ,		defaultValue:false	);
			Scribe_Values.Look(		ref notify ,			nameof(notify) ,			defaultValue:true	);
			Scribe_Values.Look(		ref pauseDuringCombat ,	nameof(pauseDuringCombat) ,	defaultValue:false	);
			Scribe_Values.Look(		ref ignoreColonyOwned ,	nameof(ignoreColonyOwned) ,	defaultValue:false	);
			Scribe_Values.Look(		ref mass_threshold ,	nameof(mass_threshold) ,	defaultValue:DefaultMassThreshold );
			base.ExposeData();

			mass_threshold = SanitizeMassThreshold(mass_threshold);
		}

	}
}

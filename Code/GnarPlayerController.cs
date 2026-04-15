using Sandbox;

namespace Gnar;

/// <summary>
/// The overarching player brain. Sits on the player prefab and owns the active state.
/// All engine ticks are forwarded down into the current state — states never talk to
/// the engine directly.
/// All [Property] fields for skating physics live here so they surface in the s&box editor.
/// </summary>
[Title( "Gnar Player Controller" ), Category( "Gnar" )]
public sealed class GnarPlayerController : Component
{
	private PlayerState _currentState;

	/// <summary>The currently active state, readable by states and UI.</summary>
	public PlayerState CurrentState => _currentState;

	// ── 01. Ground & Movement ────────────────────────────────────────────────
	[Property, Group("01. Ground & Movement")] public float Acceleration { get; set; } = 165f;
	[Property, Group("01. Ground & Movement")] public float MaxSpeed { get; set; } = 275f;
	[Property, Group("01. Ground & Movement")] public float SteerSpeed { get; set; } = 100f;
	[Property, Group("01. Ground & Movement")] public float SharpSteerSpeed { get; set; } = 250f;
	[Property, Group("01. Ground & Movement")] public float SharpTurnBrakeBypassSpeed { get; set; } = 50f;
	[Property, Group("01. Ground & Movement")] public float BrakeForce { get; set; } = 850f;
	[Property, Group("01. Ground & Movement")] public float LandingDragRate { get; set; } = 5f;
	[Property, Group("01. Ground & Movement")] public float CrouchAcceleration { get; set; } = 200f;
	[Property, Group("01. Ground & Movement")] public float CrouchMaxSpeed { get; set; } = 350f;

	// ── 02. Air & Jumping ────────────────────────────────────────────────────
	[Property, Group("02. Air & Jumping")] public float JumpForce { get; set; } = 285f;
	[Property, Group("02. Air & Jumping")] public float AirborneGravity { get; set; } = 950f;
	[Property, Group("02. Air & Jumping")] public float JumpStrengthMinimum { get; set; } = 1f;
	[Property, Group("02. Air & Jumping")] public float JumpStrengthSpeed { get; set; } = 0.3f;
	[Property, Group("02. Air & Jumping")] public float CoyoteTime { get; set; } = 0.4f;
	[Property, Group("02. Air & Jumping")] public float AirSpinSpeed { get; set; } = 2500f;
	[Property, Group("02. Air & Jumping")] public float AirSpinDelay { get; set; } = 0.09f;
	[Property, Group("02. Air & Jumping")] public float GrindOllieSpinDelay { get; set; } = 0.18f;

	// ── 03. Vert & Transition ────────────────────────────────────────────────
	[Property, Group("03. Vert & Transition")] public float SurfaceTraceDistance { get; set; } = 30f;
	[Property, Group("03. Vert & Transition")] public float VertMinAngle { get; set; } = 45f;
	[Property, Group("03. Vert & Transition")] public float VertTraceDistance { get; set; } = 100f;
	[Property, Group("03. Vert & Transition")] public float VertInsideOffset { get; set; } = 2f;
	[Property, Group("03. Vert & Transition")] public float SpeedTransferMultiplier { get; set; } = 1f;
	[Property, Group("03. Vert & Transition")] public float AirOutRotationSpeed { get; set; } = 1f;

	// ── 04. Wall Mechanics ───────────────────────────────────────────────────
	[Property, Group("04. Wall Mechanics")] public float WallBounceAngleMultiplier { get; set; } = 0.5f;
	[Property, Group("04. Wall Mechanics")] public float WallBounceDontSlowAngle { get; set; } = 25f;
	[Property, Group("04. Wall Mechanics")] public float WallBouncePushback { get; set; } = 0.1f;
	[Property, Group("04. Wall Mechanics")] public float MinWallAngle { get; set; } = 60f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantInputWindow { get; set; } = 0.25f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantRewallplantCooldown { get; set; } = 0.5f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantMinHeight { get; set; } = 40f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantKickoutForce { get; set; } = 250f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantVerticalExitSpeed { get; set; } = 400f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantDistanceFromWall { get; set; } = 5f;
	[Property, Group("04. Wall Mechanics")] public float WallPlantHoldDuration { get; set; } = 0.15f;
	[Property, Group("04. Wall Mechanics")] public float WallRideCooldown { get; set; } = 0.3f;
	[Property, Group("04. Wall Mechanics")] public float WallRideMinSpeed { get; set; } = 100f;
	[Property, Group("04. Wall Mechanics")] public float WallRideRailProximityBlock { get; set; } = 60f;
	[Property, Group("04. Wall Mechanics")] public float WallRideGravity { get; set; } = 400f;
	[Property, Group("04. Wall Mechanics")] public float WallRideJumpUpSpeed { get; set; } = 350f;
	[Property, Group("04. Wall Mechanics")] public float WallRideOffset { get; set; } = 8f;

	// ── 05. Grind & Balance ──────────────────────────────────────────────────
	[Property, Group("05. Grind & Balance")] public float GrindSpeedBoost { get; set; } = 100f;
	[Property, Group("05. Grind & Balance")] public float GrindRailGravity { get; set; } = 400f;
	[Property, Group("05. Grind & Balance")] public float GrindMinSpeed { get; set; } = 30f;
	[Property, Group("05. Grind & Balance")] public float LeanGravity { get; set; } = 0.012f;
	[Property, Group("05. Grind & Balance")] public float InstabilityBase { get; set; } = 0.3f;
	[Property, Group("05. Grind & Balance")] public float InstabilityRate { get; set; } = 0.06f;
	[Property, Group("05. Grind & Balance")] public float LeanBailAngle { get; set; } = 1000f;
	[Property, Group("05. Grind & Balance")] public float LeanAcceleration { get; set; } = 10f;
	[Property, Group("05. Grind & Balance")] public float LeanMinSpeed { get; set; } = 10f;
	[Property, Group("05. Grind & Balance")] public float LeanRandomSpeed { get; set; } = 40f;
	[Property, Group("05. Grind & Balance")] public float SameRailAddTime { get; set; } = 2.0f;
	[Property, Group("05. Grind & Balance")] public float FreshRailSubTime { get; set; } = 1.0f;
	[Property, Group("05. Grind & Balance")] public float LeanRepeatMult { get; set; } = 1f;
	[Property, Group("05. Grind & Balance")] public float LeanDirRepeatMult { get; set; } = 1.3f;
	[Property, Group("05. Grind & Balance")] public float LeanDirRepeatMin { get; set; } = 20f;
	[Property, Group("05. Grind & Balance")] public float CheeseInitial { get; set; } = 150f;
	[Property, Group("05. Grind & Balance")] public float CheeseDecayTime { get; set; } = 6f;
	[Property, Group("05. Grind & Balance")] public float BalanceSafePeriod { get; set; } = 0.4f;
	[Property, Group("05. Grind & Balance")] public float LeanVisualAngle { get; set; } = 20f;
	[Property, Group("05. Grind & Balance")] public float GrindJumpAngle { get; set; } = 45f;

	// ── 06. Manuals ──────────────────────────────────────────────────────────
	[Property, Group("06. Manuals")] public float ManualBasePitch { get; set; } = 15f;
	[Property, Group("06. Manuals")] public float ComboWindow { get; set; } = 0.25f;
	[Property, Group("06. Manuals")] public float ManualFriction { get; set; } = 60f;
	[Property, Group("06. Manuals")] public float ManualMinSpeed { get; set; } = 40f;

	// ── 07. Tricks & Combos ──────────────────────────────────────────────────
	[Property, Group("07. Tricks & Combos")] public float FlipTrickSpeed { get; set; } = 8.25f;

	// ── 08. Bailing ──────────────────────────────────────────────────────────
	[Property, Group("08. Bailing")] public float BailFriction { get; set; } = 900f;
	[Property, Group("08. Bailing")] public float BailDuration { get; set; } = 2.0f;
	[Property, Group("08. Bailing")] public float BailAlignmentThreshold { get; set; } = 0.7f;

	// ── 09. Animation & IK ───────────────────────────────────────────────────
	[Property, Group("09. Animation & IK")] public float MixamoHeightOffset { get; set; } = 0f;
	[Property, Group("09. Animation & IK")] public string RightHandBoneName { get; set; } = "mixamorig:RightHand";

	// ── 11. Walking ───────────────────────────────────────────────────
	[Property, Group("11. Walking")] public float WalkSpeed { get; set; } = 200f;
	[Property, Group("11. Walking")] public float RunSpeed { get; set; } = 350f;
	[Property, Group("11. Walking")] public float WalkJumpForce { get; set; } = 300f;
	[Property, Group("11. Walking")] public float WalkHopForce { get; set; } = 150f;
	[Property, Group("11. Walking")] public float WalkGravity { get; set; } = 800f;
	[Property, Group("11. Walking")] public float WalkTurnSpeed { get; set; } = 10f;
	[Property, Group("11. Walking")] public float WalkGroundOffset { get; set; } = 1f;
	[Property, Group("11. Walking")] public float WalkVisualOffset { get; set; } = 0f;

	// ── 10. System & References ──────────────────────────────────────────────
	[Property, Group("10. System & References")] public GameObject SkaterVisualModel { get; set; }
	[Property, Group("10. System & References")] public GameObject BoardRig { get; set; }
	[Property, Group("10. System & References")] public SkaterAudio Audio { get; set; }
	[Property, Group("10. System & References")] public SkinnedModelRenderer Animator { get; set; }
	[Property, Group("10. System & References")] public float BulletTimeScale { get; set; } = 0.2f;
	[Property, Group("10. System & References")] public bool ShowPhysicsHull { get; set; } = false;

	/// <summary>
	/// Transitions to a new state. Calls Exit() on the outgoing state and
	/// Enter() on the incoming state.
	/// </summary>
	public void ChangeState( PlayerState newState )
	{
		_currentState?.Exit();
		_currentState = newState;
		_currentState?.Enter();
	}

	protected override void OnStart()
	{
		// Boot into skating by default.
		ChangeState( new SkatingState( this ) );

		if ( Animator != null )
		{
			Animator.OnFootstepEvent += OnFootstep;
		}
	}

	private void OnFootstep( SceneModel.FootstepEvent e )
	{
		Sound.Play( "boot_step", Transform.Position );
	}

	protected override void OnUpdate()
	{
		// ── CARTRIDGE SWAP: Drop-board toggle (THUG style) ───────────────────
		// Slot1 = '1' key / DpadWest on gamepad.
		if ( Input.Pressed( "Slot1" ) )
		{
			if ( _currentState is SkatingState )
			{
				ChangeState( new WalkingState( this ) );
			}
			else if ( _currentState is WalkingState )
			{
				ChangeState( new SkatingState( this ) );
			}
		}

		_currentState?.Update();
	}

	protected override void OnFixedUpdate() => _currentState?.FixedUpdate();
}

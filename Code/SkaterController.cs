using System;
using Sandbox;

namespace Gnar;

public sealed partial class SkaterController : Component
{
	// Manual physics fields (replacing CharacterController)
	protected Vector3 velocity = Vector3.Zero;

	// Ground movement
	[Property, Group("01. Ground & Movement")] public float Acceleration { get; set; } = 400f;
	[Property, Group("01. Ground & Movement")] public float MaxSpeed { get; set; } = 450f;
	[Property, Group("01. Ground & Movement")] public float SteerSpeed { get; set; } = 150f;
	[Property, Group("01. Ground & Movement")] public float SharpSteerSpeed { get; set; } = 250f;      // THUG: Physics_Ground_Sharp_Rotation — turn rate when brake+side held
	[Property, Group("01. Ground & Movement")] public float SharpTurnBrakeBypassSpeed { get; set; } = 50f; // THUG: speed threshold above which brake is suppressed when steering
	[Property, Group("01. Ground & Movement")] public float BrakeForce { get; set; } = 600f;
	// How fast excess landing speed decays to MaxSpeed (THUG: Physics_Heavy_Air_Friction).
	// Higher = snappier return to ground max. ~5 feels like 0.5s bleed from full crouch speed.
	[Property, Group("01. Ground & Movement")] public float LandingDragRate { get; set; } = 5f;

	// Ollie (Jump) properties
	[Property, Group("01. Ground & Movement")] public float CrouchAcceleration { get; set; } = 600f;
	[Property, Group("01. Ground & Movement")] public float CrouchMaxSpeed { get; set; } = 700f;
	[Property, Group("02. Air & Jumping")] public float JumpForce { get; set; } = 400f;
	[Property, Group("02. Air & Jumping")] public float AirborneGravity { get; set; } = 750f; // Default world is ~800. Lower = floatier hangtime!
	[Property, Group("02. Air & Jumping")] public float JumpStrengthMinimum { get; set; } = 0.75f;
	[Property, Group("02. Air & Jumping")] public float JumpStrengthSpeed { get; set; } = 0.3f;
	[Property, Group("02. Air & Jumping")] public float CoyoteTime { get; set; } = 0.4f;

	// Surface alignment (Phase 1: Detection & Rotation)
	[Property, Group("03. Vert & Transition")] public float SurfaceTraceDistance { get; set; } = 50f;

	// Phase 3 & 4: Vert/wall riding properties
	[Property, Group("03. Vert & Transition")] public float VertMinAngle { get; set; } = 45f;
	[Property, Group("03. Vert & Transition")] public float VertTraceDistance { get; set; } = 100f;
	[Property, Group("03. Vert & Transition")] public float VertInsideOffset { get; set; } = 2f;
	[Property, Group("03. Vert & Transition")] public float SpeedTransferMultiplier { get; set; } = 0.75f;
	[Property, Group("03. Vert & Transition")] public float AirOutRotationSpeed { get; set; } = 1f;
	[Property, Group("02. Air & Jumping")] public float AirSpinSpeed { get; set; } = 325f;

	// Wall bounce properties
	[Property, Group("04. Wall Mechanics")] public float WallBounceAngleMultiplier { get; set; } = 0.5f; // How much to rotate away from wall
	[Property, Group("04. Wall Mechanics")] public float WallBounceDontSlowAngle { get; set; } = 25f; // Glancing hits below this angle don't slow you
	[Property, Group("04. Wall Mechanics")] public float WallBouncePushback { get; set; } = 0.1f; // 10% push away from wall
	[Property, Group("04. Wall Mechanics")] public float MinWallAngle { get; set; } = 60f; // Surface must be this steep to be considered a wall

	// Wall Plant properties
	[Property, Group("04. Wall Mechanics")] public float WallPlantInputWindow { get; set; } = 0.25f;          // Seconds after Jump press that a wall plant can fire
	[Property, Group("04. Wall Mechanics")] public float WallPlantRewallplantCooldown { get; set; } = 0.5f;  // Min seconds between successive plants
	[Property, Group("04. Wall Mechanics")] public float WallPlantMinHeight { get; set; } = 40f;             // Min height above ground required to plant
	[Property, Group("04. Wall Mechanics")] public float WallPlantKickoutForce { get; set; } = 250f;          // Horizontal burst away from wall on plant
	[Property, Group("04. Wall Mechanics")] public float WallPlantVerticalExitSpeed { get; set; } = 400f;    // Upward pop applied on plant
	[Property, Group("04. Wall Mechanics")] public float WallPlantDistanceFromWall { get; set; } = 5f;       // Push-back distance to clear the wall hull on plant
	[Property, Group("04. Wall Mechanics")] public float WallPlantHoldDuration { get; set; } = 0.15f;        // Seconds the skater sticks to the wall before popping

	// Wall Ride properties
	[Property, Group("04. Wall Mechanics")] public float WallRideCooldown { get; set; } = 0.3f;              // Min seconds between successive wall rides
	[Property, Group("04. Wall Mechanics")] public float WallRideMinSpeed { get; set; } = 100f;              // Min along-wall speed required to enter / stay on wall
	[Property, Group("04. Wall Mechanics")] public float WallRideRailProximityBlock { get; set; } = 60f;     // If a rail is within this distance, defer to grind snap
	[Property, Group("04. Wall Mechanics")] public float WallRideGravity { get; set; } = 400f;               // Downward gravity while riding the wall
	[Property, Group("04. Wall Mechanics")] public float WallRideJumpUpSpeed { get; set; } = 350f;           // Upward boost on wallie jump
	[Property, Group("04. Wall Mechanics")] public float WallRideOffset { get; set; } = 8f;                  // Float distance from wall face

	// Grind properties
	[Property, Group("05. Grind & Balance")] public float GrindSpeedBoost { get; set; } = 120f;
	[Property, Group("05. Grind & Balance")] public float GrindRailGravity { get; set; } = 400f;
	[Property, Group("05. Grind & Balance")] public float GrindMinSpeed { get; set; } = 30f;

	// Balance meter — inverted pendulum parameters
	[Property, Group("05. Grind & Balance")] public float LeanGravity { get; set; } = 0.003f;         // Pendulum self-reinforcement constant
	[Property, Group("05. Grind & Balance")] public float InstabilityBase { get; set; } = 0.06f;      // Always-on instability floor
	[Property, Group("05. Grind & Balance")] public float InstabilityRate { get; set; } = 0.008f;     // Instability growth per second of grind history
	[Property, Group("05. Grind & Balance")] public float LeanBailAngle { get; set; } = 3000f;        // |lean| threshold that triggers bail
	[Property, Group("05. Grind & Balance")] public float LeanAcceleration { get; set; } = 80f;       // Lean velocity delta per button press per second
	[Property, Group("05. Grind & Balance")] public float LeanMinSpeed { get; set; } = 5f;            // Minimum drift velocity when no input
	[Property, Group("05. Grind & Balance")] public float LeanRandomSpeed { get; set; } = 12f;        // Drift noise magnitude (no-input jitter)
	[Property, Group("05. Grind & Balance")] public float SameRailAddTime { get; set; } = 2.0f;       // Penalty: seconds added when re-grinding same rail
	[Property, Group("05. Grind & Balance")] public float FreshRailSubTime { get; set; } = 1.0f;      // Reward: seconds removed when hitting a fresh rail
	[Property, Group("05. Grind & Balance")] public float LeanRepeatMult { get; set; } = 0.7f;        // Lean position carry-over fraction on re-entry
	[Property, Group("05. Grind & Balance")] public float LeanDirRepeatMult { get; set; } = 1.3f;     // Lean velocity carry-over multiplier on re-entry
	[Property, Group("05. Grind & Balance")] public float LeanDirRepeatMin { get; set; } = 20f;       // Minimum lean velocity magnitude after carry-over
	[Property, Group("05. Grind & Balance")] public float CheeseInitial { get; set; } = 150f;         // Anti-cheese penalty initial value
	[Property, Group("05. Grind & Balance")] public float CheeseDecayTime { get; set; } = 3.0f;       // Seconds for cheese to fully decay to zero
	[Property, Group("05. Grind & Balance")] public float BalanceSafePeriod { get; set; } = 0.4f;     // Seconds of safe-period protection on grind entry

	// Visual lean tilt
	[Property, Group("05. Grind & Balance")] public float LeanVisualAngle { get; set; } = 20f;        // Max tilt degrees at full lean (board gets full, body gets 30%)
	[Property, Group("06. Manuals")] public float ManualBasePitch { get; set; } = 15f;        // Base wheelie offset in degrees (nose up for manual, nose down for nose manual)

	// Bail properties
	[Property, Group("08. Bailing")] public float BailFriction { get; set; } = 150f;           // Deceleration force per second while bailing
	[Property, Group("08. Bailing")] public float BailDuration { get; set; } = 2.0f;           // Seconds before skater recovers
	[Property, Group("08. Bailing")] public float BailAlignmentThreshold { get; set; } = 0.7f; // cos(45°) — below this dot product = crooked landing

	// Skater's 3D model (for independent visual rotation)
	[Property, Group("10. System & References")] public GameObject SkaterVisualModel { get; set; }

	// Board rig — child of Skater, parent of the board mesh; rotated independently for tricks (kickflips, etc.)
	[Property, Group("10. System & References")] public GameObject BoardRig { get; set; }

	// Audio mixer — handles all sound playback so physics code stays clean.
	[Property, Group("10. System & References")] public SkaterAudio Audio { get; set; }

	// Debug: Bullet time
	[Property, Group("10. System & References")] public float BulletTimeScale { get; set; } = 0.2f;

	// Debug: Physics hull visualiser — toggle in the Inspector to see the collision box in-game.
	[Property, Group("10. System & References")] public bool ShowPhysicsHull { get; set; } = false;

	// Public accessor for velocity (used by camera)
	public Vector3 Velocity => velocity;

	private bool isRolling = false;

	// ── Per-frame shared input (written by OnFixedUpdate setup, read by state handlers via ctx) ──
	protected float steer;
	protected bool pushForward;
	protected bool brake;
	protected bool shouldJump;
	// Buffered in OnUpdate so Input.Pressed survives into OnFixedUpdate ticks.
	public bool WantsToTrick { get; set; }

	// ── State machine ─────────────────────────────────────────────────────────
	public SkaterState CurrentState { get; private set; } = SkaterState.Ground;
	public SkaterFlags Flags { get; private set; } = new();
	private ISkaterState _currentHandler = new GroundState();

	// Computed compat: old bool names now derived from authoritative state.
	// Reads everywhere work unchanged; only writes must use SetState() / Flags.
	protected bool isGrounded => CurrentState == SkaterState.Ground;
	protected bool isVertAir => Flags.Has( SkaterFlag.VertAir );
	protected bool onVert => Flags.Has( SkaterFlag.TrackingVert );
	// ─────────────────────────────────────────────────────────────────────────

	// Ollie state
	private bool jumpReady = false;
	private float currentJumpStrength = 0f;
	private float currentCoyoteTime = 0f;
	private bool hasJumped = false;

	// SkateHelper collision box properties
	private float bodyGirth = 8f; // Collision width when grounded
	private float bodyGirthAir = 2f; // Collision width when airborne
	private float collHeight = 15f; // Capsule height

	// Rotation
	private Rotation realRotation = Rotation.Identity;
	private bool snapRotation = false;

	// Phase 3 & 4: Vert state tracking
	private Vector3 groundNormal = Vector3.Up;
	private Vector3 vertNormal = Vector3.Zero;

	// Debug: Bullet time state
	private bool bulletTimeEnabled = false;

	// Track accumulated air spin separately from rotation deltas
	private float accumulatedAirSpin = 0f;

	// Switch (fakie) stance — toggled by 180° spins, persists across landings
	private bool isSwitch = false;
	public bool IsSwitch => isSwitch;

	// Skinned renderer — resolved from SkaterVisualModel on start; drives animgraph parameters.
	private SkinnedModelRenderer _skaterRenderer;

	// Bail visual — drives the forward-flop pitch animation
	private float _bailVisualPitch = 0f;

	// Head tracking — local-space look vector frozen at takeoff so head spins with body in air
	private Vector3 _frozenLookLocal = Vector3.Zero;

	// Crouch blend — driven by jump-hold input, feeds crouch_amount animgraph parameter
	private float _currentCrouchWeight = 0f;

	// Model yaw offset — default 0° for Mixamo anims, only idle needs 90° sidestance.
	private float _animModelYaw = 0f;

	// Board trick spin — roll for flips, yaw for shuv-its
	private float _currentBoardRoll = 0f;
	private float _targetBoardRoll = 0f;
	private float _currentBoardYaw = 0f;
	private float _targetBoardYaw = 0f;

	// Air spin input delay — prevents quick taps from rotating the skater
	private float _airSteerTimer = 0f;
	[Property, Group("02. Air & Jumping")] public float AirSpinDelay { get; set; } = 0.15f;    // Seconds stick must be held before air spin begins
	[Property, Group("07. Tricks & Combos")] public float FlipTrickSpeed { get; set; } = 12f;    // How fast board lerps to target rotation (higher = snappier)
	[Property, Group("09. Animation & IK")] public float MixamoHeightOffset { get; set; } = 0f; // Z offset for non-idle Mixamo anims — tune in editor until feet sit on board
	private Vector3 _visualBaseLocalPos;
	private Vector3 _boardRigBaseLocalPos;

	// Track last surface angle to prevent bad air leveling on steep ramps
	private float lastSurfaceAngle = 0f;

	// How long side-input has been continuously held — for sharp-turn ramp-up when nearly stopped (THUG: STOPPED_TURN_RAMP_TIME)
	private float _steerHeldTime = 0f;
	
	// State tracking for debug log throttling
	private bool wasGlassTubeEngaged = false;

	// Grind state
	private ProceduralRail _activeRail = null;
	private Vector3 _grindRailDir = Vector3.Zero;
	internal bool _cameFromGrind = false;         // set by GrindState.OnExit; read+cleared by AirState.OnEnter
	internal bool _grindJumpedWithSpin = false;   // jump pressed while steer held during grind → skip neutral-stick gate
	private float _grindSnapCooldown = 0f;  // blocks re-snap after grind exit (prevents end-of-rail speed accumulation)

	// Grind balance state — inverted pendulum
	private float _grindLean = 0f;           // Current tilt position (0 = centered)
	private float _grindLeanDir = 0f;        // Lean velocity (player corrects this, not lean directly)
	private float _grindTime = 0f;           // Accumulated instability time (carries same-rail history)
	private float _grindCheese = 0f;         // Anti-cheese penalty applied to next grind entry
	private Guid _lastGrindRailId = Guid.Empty; // Rail identity for same-rail detection

	// Manual balance state — separate pool, no cross-talk with grind
	private float _manualLean = 0f;
	private float _manualLeanDir = 0f;
	private float _manualTime = 0f;
	private float _manualCheese = 0f;

	// Shared safe-period guard (reset on entry to either state)
	private float _balanceSafeTimer = 0f;    // Time since state entry (for safe-period ramp)
	private bool _balanceReleased = false;   // Guard: ignore held buttons until released

	// Manual input buffer — Down→Up or Up→Down sequence detection (Neversoft: script VM handled this)
	private string _lastDirectionPressed = "";
	private float _directionInputTimer = 0f;
	private bool _isNoseManual = false;  // false = Manual (tail), true = Nose Manual (nose)
	private bool _pendingManual = false; // Set when combo fires in air; consumed on landing

	// Wall ride / plant state
	internal float _wallPlantInputBuffer = 0f;    // Seconds remaining in the plant window (Jump pressed in air)
	internal float _lastWallPlantTime    = -999f; // Time.Now at last successful wall plant (cooldown)
	internal float _lastWallRideTime     = -999f; // Time.Now at last wall ride entry (cooldown + ground-feeler grace)
	internal float _wallPlantEnteredAt   = 0f;    // Time.Now when WallPlantState was entered
	internal Vector3 _wallPlantExitVel   = Vector3.Zero; // Velocity to apply when WallPlantState releases
	internal Vector3 _lastSurfaceNormal  = Vector3.Up; // Wall normal cached on wall-state entry

	// Manual properties
	[Property, Group("06. Manuals")] public float ComboWindow { get; set; } = 0.25f;      // Seconds to complete Down→Up / Up→Down sequence
	[Property, Group("06. Manuals")] public float ManualFriction { get; set; } = 60f;      // Speed reduction per second while in manual
	[Property, Group("06. Manuals")] public float ManualMinSpeed { get; set; } = 40f;      // Below this speed, exit manual to ground

	// Public accessor for HUD
	public float GrindLean => _grindLean;
	public float GrindLeanNormalized => LeanBailAngle > 0f ? MathF.Max( -1f, MathF.Min( 1f, _grindLean / LeanBailAngle ) ) : 0f;
	public float ManualLean => _manualLean;
	public float ManualLeanNormalized => LeanBailAngle > 0f ? MathF.Max( -1f, MathF.Min( 1f, _manualLean / LeanBailAngle ) ) : 0f;
	public bool IsNoseManual => _isNoseManual;

	// NEVERSOFT GHOST SKATER: The memory variables that anchor us to the ramp
	private Vector3 vertGhostPos = Vector3.Zero;     // The "Ghost" position locked to the lip height
	private Vector3 vertGhostNormal = Vector3.Zero;  // The wall normal we remember from takeoff

	// Single transition point — all state changes go through here (mirrors THUG's SetState).
	// OnExit and OnEnter handle per-state enter/exit cleanup.
	public void SetState( SkaterState next )
	{
		if ( CurrentState == next ) return;
		_currentHandler?.OnExit( this );
		CurrentState = next;
		_currentHandler = next switch
		{
			SkaterState.Ground     => new GroundState(),
			SkaterState.Air        => new AirState(),
			SkaterState.Grind      => new GrindState(),
			SkaterState.Manual     => new ManualState(),
			SkaterState.Bail       => new BailState(),
			SkaterState.Wall       => new WallState(),
			SkaterState.WallPlant  => new WallPlantState(),
			_                      => _currentHandler
		};
		_currentHandler?.OnEnter( this );
	}

	// Spawn point — captured on start, restored on respawn
	private Vector3 _spawnPosition;
	private Rotation _spawnRotation;

	protected override void OnStart()
	{
		realRotation = GameObject.WorldRotation;
		_spawnPosition = GameObject.WorldPosition;
		_spawnRotation = GameObject.WorldRotation;
		_skaterRenderer = SkaterVisualModel?.Components.Get<SkinnedModelRenderer>( true );
		if ( SkaterVisualModel != null )
			_visualBaseLocalPos = SkaterVisualModel.LocalPosition;
		if ( BoardRig != null )
			_boardRigBaseLocalPos = BoardRig.LocalPosition;
	}

	void Respawn()
	{
		SetState( SkaterState.Ground );
		velocity = Vector3.Zero;
		accumulatedAirSpin = 0f;
		isSwitch = false;
		_grindLean = 0f;
		_grindLeanDir = 0f;
		_grindTime = 0f;
		_manualLean = 0f;
		_manualLeanDir = 0f;
		_manualTime = 0f;
		realRotation = _spawnRotation;
		GameObject.WorldPosition = _spawnPosition;
		GameObject.WorldRotation = _spawnRotation;
	}

	protected override void OnFixedUpdate()
	{
		// DEBUG: Bullet Time Toggle (Press Tab to toggle slow motion on/off)
		if ( Input.Pressed( "BulletTime" ) )
		{
			bulletTimeEnabled = !bulletTimeEnabled;
			Log.Info( $"Bullet Time: {(bulletTimeEnabled ? "ON" : "OFF")}" );
		}

		// Respawn (Press ` to reset to spawn point)
		if ( Input.Pressed( "Respawn" ) )
		{
			Respawn();
			return;
		}

		Scene.TimeScale = bulletTimeEnabled ? BulletTimeScale : 1f;

		// 1. INPUT HANDLING — written to shared fields so state handlers can read via ctx
		steer = 0f;
		if ( Input.Down( "Left" ) ) steer = 1f;
		if ( Input.Down( "Right" ) ) steer = -1f;
		// Track continuous side-press duration for stopped sharp-turn ramp-up (THUG: GetPressedTime)
		_steerHeldTime = Math.Abs( steer ) > 0.01f ? _steerHeldTime + Time.Delta : 0f;

		pushForward = Input.Down( "Forward" );
		brake = Input.Down( "Backward" );

		// Ollie input - hold to crouch/charge, release to jump
		bool jumpPressed = Input.Down( "Jump" );
		shouldJump = false;

		// Block all player input during bail — no ollie/push escape.
		if ( CurrentState == SkaterState.Bail )
		{
			steer = 0f;
			pushForward = false;
			brake = false;
			jumpPressed = false;
			jumpReady = false;   // Kill any charge built up before bail started
			shouldJump = false;  // Belt-and-suspenders: never let a jump fire from bail
		}

		if ( jumpPressed )
		{
			jumpReady = true;
		}
		else
		{
			// Released jump button - try to ollie
			if ( jumpReady && CanJump() )
			{
				shouldJump = true;
			}
			else
			{
				currentJumpStrength = JumpStrengthMinimum;
			}
			jumpReady = false;
		}

		// Jump charge — runs every frame while held, so longer crouch = higher ollie
		if ( jumpReady )
		{
			currentJumpStrength += Time.Delta * JumpStrengthSpeed;
			currentJumpStrength = Math.Min( currentJumpStrength, 1f );
		}

		// ── 2. ACTIVE STATE PHYSICS ────────────────────────────────────────────
		// Routes the frame to GroundState, AirState, or GrindState.
		// Exactly one handler runs per frame — no overlap, no state bleed.
		_currentHandler?.OnFixedUpdate( this );

		// ── 3. POST-PHYSICS PASS ──────────────────────────────────────────────
		// Mirrors THUG's maybe_stick_to_rail(): runs AFTER movement so grind
		// transitions can never bleed into the same frame's airborne logic.
		HandleGrindState();

		// ── 4. ALIGNMENT & OUTPUT ─────────────────────────────────────────────
		PerformSurfaceAlignment();
		GameObject.WorldRotation = realRotation;
	}

	protected override void OnUpdate()
	{
		// Buffer trick input here so it survives the OnFixedUpdate tick boundary.
		if ( Input.Pressed( "Attack1" ) ) WantsToTrick = true;

		if ( snapRotation )
		{
			snapRotation = false;
		}

		if ( SkaterVisualModel != null )
		{
			float switchYaw = isSwitch ? 180f : 0f;
			if ( CurrentState == SkaterState.Bail )
{
    // Flop the model forward — pitch from 0° → 90° over ~0.4 seconds.
    // WorldRotation overrides the entire hierarchy — nothing can fight it.
    _bailVisualPitch = MathF.Min( _bailVisualPitch + Time.Delta * 225f, 90f );
    SkaterVisualModel.WorldRotation = realRotation * Rotation.FromPitch( _bailVisualPitch ) * Rotation.FromYaw( 90f );
    if ( BoardRig != null ) BoardRig.LocalRotation = Rotation.FromRoll( 180f );
}
			else if ( CurrentState == SkaterState.Grind )
			{
				// Grind lean — left/right tilt. Forward-facing model uses Pitch for side-to-side.
				_bailVisualPitch = 0f;
				_animModelYaw = MathX.Lerp( _animModelYaw, 0f, Time.Delta * 10f );
				float leanRoll = GrindLeanNormalized * LeanVisualAngle;
				if ( BoardRig != null )
					BoardRig.LocalRotation = Rotation.FromRoll( leanRoll );
				SkaterVisualModel.WorldRotation = realRotation
					* Rotation.FromRoll( leanRoll * 0.3f )
					* Rotation.FromYaw( switchYaw + _animModelYaw );
			}
			else if ( CurrentState == SkaterState.Manual )
			{
				// Manual lean — front/back tilt. Forward-facing model uses Roll for front-to-back.
				// Nose manual tilts forward (positive), regular manual tilts back (negative).
				_bailVisualPitch = 0f;
				_animModelYaw = MathX.Lerp( _animModelYaw, 0f, Time.Delta * 10f );
				float basePitch = _isNoseManual ? -ManualBasePitch : ManualBasePitch;
				float leanPitch = basePitch + ManualLeanNormalized * LeanVisualAngle;
				if ( BoardRig != null )
					BoardRig.LocalRotation = Rotation.FromPitch( leanPitch );
				SkaterVisualModel.WorldRotation = realRotation
					* Rotation.FromPitch( leanPitch * 0.3f )
					* Rotation.FromYaw( switchYaw + _animModelYaw );
			}
			else if ( !isGrounded )
			{
				_bailVisualPitch = 0f;
				_animModelYaw = MathX.Lerp( _animModelYaw, 0f, Time.Delta * 10f );
				SkaterVisualModel.WorldRotation = realRotation * Rotation.FromYaw( accumulatedAirSpin + switchYaw + _animModelYaw );
				_currentBoardRoll = _currentBoardRoll.LerpTo( _targetBoardRoll, Time.Delta * FlipTrickSpeed );
				_currentBoardYaw = _currentBoardYaw.LerpTo( _targetBoardYaw, Time.Delta * FlipTrickSpeed );
				if ( BoardRig != null )
				{
					BoardRig.LocalRotation = Rotation.FromYaw( _currentBoardYaw ) * Rotation.FromRoll( _currentBoardRoll );
				}
			}
			else
			{
				_bailVisualPitch = 0f;
				_currentBoardRoll = 0f;
				_targetBoardRoll = 0f;
				_currentBoardYaw = 0f;
				_targetBoardYaw = 0f;
				// Only idle needs 90° sidestance; everything else is 0° (Mixamo forward-facing).
				float targetModelYaw = velocity.Length > 10f ? 0f : 90f;
				_animModelYaw = MathX.Lerp( _animModelYaw, targetModelYaw, Time.Delta * 10f );
				SkaterVisualModel.WorldRotation = realRotation * Rotation.FromYaw( switchYaw + _animModelYaw );
				// Counter-rotate the board only when idle rotates the body.
				if ( BoardRig != null ) BoardRig.LocalRotation = Rotation.FromYaw( -_animModelYaw );
			}
		}

		// Height offset — idle sits perfectly, Mixamo anims need a vertical nudge.
		// BoardRig is a child of SkaterVisualModel so counter-move it to keep the board in place.
		if ( SkaterVisualModel != null )
		{
			bool isIdle = isGrounded && velocity.Length <= 10f;
			bool isAirborne = CurrentState == SkaterState.Air;
			float heightOffset = ( isIdle || isAirborne ) ? 0f : MixamoHeightOffset;
			SkaterVisualModel.LocalPosition = _visualBaseLocalPos + Vector3.Up * heightOffset;
			if ( BoardRig != null && CurrentState != SkaterState.Bail )
				BoardRig.LocalPosition = _boardRigBaseLocalPos + Vector3.Down * heightOffset;
		}

		// Head tracking: camera-follow on ground, frozen look-at-board in air.
		// While grounded: display camera-forward, but pre-bake the air pose (down+forward)
		// so the frozen value is already tilted down the instant he leaves the ground.
		if ( _skaterRenderer != null && Scene.Camera != null )
		{
			bool isIdle = isGrounded && velocity.Length <= 10f;
			if ( isGrounded )
			{
				// Display: normal camera-follow
				Vector3 worldLookPos = Scene.Camera.WorldPosition + Scene.Camera.WorldRotation.Forward * 500f;
				Vector3 localLookPos = _skaterRenderer.GameObject.Transform.World.PointToLocal( worldLookPos );
				_skaterRenderer.Set( "look_at", localLookPos );

				// Pre-bake the air pose with the down offset so it's ready at takeoff.
				Vector3 airWorldPos = Scene.Camera.WorldPosition + Scene.Camera.WorldRotation.Forward * 300f + Vector3.Down * 50f;
				_frozenLookLocal = _skaterRenderer.GameObject.Transform.World.PointToLocal( airWorldPos );
			}
			else
			{
				// In air: replay the frozen local value — spins naturally with the body.
				_skaterRenderer.Set( "look_at", _frozenLookLocal );
			}
			_skaterRenderer.Set( "look_at_weight", isIdle ? 0.0f : 1.0f );
		}

		// Crouch blend + state machine switches.
		if ( _skaterRenderer != null )
		{
			// State machine params
			_skaterRenderer.Set( "is_moving", velocity.Length > 10f );
			_skaterRenderer.Set( "is_charging", Input.Down( "Jump" ) && isGrounded );
			_skaterRenderer.Set( "is_grounded", isGrounded );
			_skaterRenderer.Set( "is_grinding", CurrentState == SkaterState.Grind );
			_skaterRenderer.Set( "is_manual", CurrentState == SkaterState.Manual );
			_skaterRenderer.Set( "is_grabbing", Input.Down( "Attack2" ) && CurrentState == SkaterState.Air );

			// Crouch blend — hold Jump to squat, release to stand.
			float targetCrouch = Input.Down( "Jump" ) && isGrounded ? 1.0f : 0.0f;
			_currentCrouchWeight = MathX.Lerp( _currentCrouchWeight, targetCrouch, Time.Delta * 15f );
			_skaterRenderer.Set( "crouch_amount", _currentCrouchWeight );
		}

		// ── PHYSICS HULL VISUALISER ──────────────────────────────────────────────
		// Toggle ShowPhysicsHull in the Inspector (group "10. System & References").
		// Green = grounded, Yellow = airborne.
		// Cyan sphere = wall-detection probe radius used by Air.cs.
		if ( ShowPhysicsHull )
		{
			Vector3 origin = GameObject.WorldPosition;

			// Main movement hull (same box SkateHelper traces with).
			float  g    = bodyGirth;
			Vector3 hullMins = origin + new Vector3( -g, -g,  0f ) + Vector3.Up * 15f;
			Vector3 hullMaxs = origin + new Vector3(  g,  g, 10f ) + Vector3.Up * 15f;
			Gizmo.Draw.Color = isGrounded ? Color.Green : Color.Yellow;
			Gizmo.Draw.LineBBox( new BBox( hullMins, hullMaxs ) );

			// Wall-probe sphere (tight 8u sphere cast fired when HitWall=true in Air).
			if ( !isGrounded )
			{
				Vector3 probeOrigin = origin + Vector3.Up * 15f;
				Gizmo.Draw.Color = Color.Cyan;
				Gizmo.Draw.LineSphere( new Sphere( probeOrigin, 8f ) );
			}

			// Velocity arrow so direction is obvious.
			if ( velocity.Length > 10f )
			{
				Gizmo.Draw.Color = Color.White;
				Gizmo.Draw.Arrow( origin + Vector3.Up * 20f, origin + Vector3.Up * 20f + velocity.Normal * 30f, 5f, 2f );
			}
		}
	}

	void PerformSurfaceAlignment()
	{
		// Only tilt to match surfaces if we are ACTUALLY rolling on them.
		// Manual is a grounded-movement state — it needs the same tilting as Ground.
		bool onSurface = isGrounded || CurrentState == SkaterState.Manual;
		if ( onSurface && !snapRotation )
{
    // Use the ground normal from the ground detection system (no redundant trace)
    Rotation targetRotation = FromToRotation( realRotation.Up, groundNormal ) * realRotation;
    realRotation = Rotation.Slerp( realRotation, targetRotation, 10f * Time.Delta );
}
		// Only level out during small ollies, NOT if we just left a steep ramp (prevents push-out on tiny bounces)
else if ( !onVert && lastSurfaceAngle < 30f ) 
{
    Rotation levelRotation = Rotation.FromYaw( realRotation.Yaw() );
    realRotation = Rotation.Slerp( realRotation, levelRotation, 5f * Time.Delta );
}
	}

	// Phase 2: FromToRotation helper - aligns one direction to another
	Rotation FromToRotation( Vector3 from, Vector3 to )
	{
		Vector3 axis = Vector3.Cross( from, to );
		float angle = Vector3.GetAngle( from, to );

		// Handle 180 degree case (opposite directions)
		if ( angle >= 179.9f )
		{
			var right = Vector3.Cross( from, Vector3.Right );
			axis = Vector3.Cross( right, from );
			if ( axis.LengthSquared < 0.000001f )
				axis = Vector3.Up;
		}

		return AngleAxis( angle, axis.Normal );
	}

	// Helper: Create rotation from angle and axis
	Rotation AngleAxis( float angleDegrees, Vector3 axis )
	{
		axis = axis.Normal;
		float angleRadians = angleDegrees * ((float)Math.PI / 180f) * 0.5f;
		axis *= (float)Math.Sin( angleRadians );
		return new Rotation( axis.x, axis.y, axis.z, (float)Math.Cos( angleRadians ) );
	}

	bool CanJump()
	{
		if ( CurrentState == SkaterState.Bail ) return false;
		if ( isGrounded ) return true;
		if ( CurrentState == SkaterState.Manual ) return true; // Manual is grounded — ollie always allowed
		if ( currentCoyoteTime > 0f && !hasJumped ) return true;
		return false;
	}

	// Phase 1: Check if surface normal indicates a vert surface
	bool IsValidVert( Vector3 normal )
	{
		// Vert surfaces have steep angles (>= VertMinAngle degrees from up)
		float angle = Vector3.GetAngle( normal, Vector3.Up );
		return angle >= VertMinAngle;
	}

	void SimulateVertAir()
	{
		// NEVERSOFT GHOST SKATER ALGORITHM
		// Instead of tracing from Terry's position (which misses at apex), we trace from the "Ghost"
		// The Ghost stays anchored at the lip height, but follows Terry's X/Y position
		
		if ( !isVertAir )
		{
			// Not in VERT_AIR state, nothing to do
			if ( wasGlassTubeEngaged )
			{
				// Log.Info( $"[GHOST] DISENGAGED | Not in VERT_AIR state" );
				wasGlassTubeEngaged = false;
			}
			return;
		}
		
		// THE GNAR RE-ENTRY & BAILOUT GUARD
		// If Terry's downward velocity takes him even 1 unit below the physical lip, turn off the Ghost!
		// This is both the natural re-entry point AND the failsafe to prevent getting stuck in air forever
		if ( velocity.z < 0 && GameObject.WorldPosition.z < vertGhostPos.z )
		{
			Flags.Clear( SkaterFlag.VertAir ); // Turn off the Ghost - standard physics taking over
			// Log.Info( $"[GHOST] RE-ENTRY | Handoff to physics at Z: {GameObject.WorldPosition.z:F1}" );
			
			// THE RE-ENTRY NUDGE: Give Terry a tiny push outward so ground-trace catches
			// the transition curve instead of scraping the vertical wall
			GameObject.WorldPosition += new Vector3( vertGhostNormal.x, vertGhostNormal.y, 0 ).Normal * 2f;
			
			wasGlassTubeEngaged = false;
			
			// CRITICAL: Return immediately so the rest of the Ghost script
			// doesn't accidentally snap him back into the wall this frame
			return;
		}
		
// 1. HORIZONTAL TRACKING: Use Terry's X/Y to allow cross-ramp airs, but use the Ghost's stored Z (lip height)
	Vector3 ghostStart = new Vector3( GameObject.WorldPosition.x, GameObject.WorldPosition.y, vertGhostPos.z );

	// 2. FLATTEN THE NORMAL: Ensure we only trace perfectly horizontally, ignoring up/down slopes
	Vector3 flatNormal = new Vector3( vertGhostNormal.x, vertGhostNormal.y, 0 ).Normal;

	// 3. THE TRACE: From outside the ramp, pointing perfectly flat inward (wider sweep for fast airs)
	Vector3 traceStart = ghostStart + (flatNormal * 200f);  // Doubled for high-speed horizontal movement
	Vector3 traceEnd = ghostStart - (flatNormal * 200f);

	var ghostTrace = Scene.Trace.Sphere( 5f, traceStart, traceEnd )
		.IgnoreGameObjectHierarchy( GameObject )
			.Run();
		
		if ( ghostTrace.Hit )
		{
			// Triple-check if this is a rideable vert surface
			bool hasVertTag = ghostTrace.Tags.Contains( "vert" );
			bool hasSkateableTag = ghostTrace.Tags.Contains( "skateable" );
			bool surfaceHasVertTag = ghostTrace.Surface != null && ghostTrace.Surface.Tags != null && ghostTrace.Surface.Tags.Contains( "vert" );
			bool isRideableVert = hasVertTag || hasSkateableTag || surfaceHasVertTag;
			
			if ( !isRideableVert )
			{
				// Hit something that's not a ramp - end VERT_AIR
				Flags.Clear( SkaterFlag.VertAir );
				// Log.Info( $"[GHOST] Lost ramp - hit non-rideable surface" );
				wasGlassTubeEngaged = false;
				return;
			}
			
			// State change logging
			if ( !wasGlassTubeEngaged )
			{
				// Log.Info( $"[GHOST] TRACKING | GhostZ: {vertGhostPos.z:F1} | TerryZ: {GameObject.WorldPosition.z:F1}" );
				wasGlassTubeEngaged = true;
			}
			
			// 3. UPDATE THE GHOST MEMORY: Normal can change as we follow curved ramps!
			vertGhostNormal = ghostTrace.Normal;
			
		// 4. THE ANTI-SLIP CLAMP: Never let the lip memory drop down, only step it up if we find a higher point
		if ( ghostTrace.HitPosition.z > vertGhostPos.z )
		{
			vertGhostPos.z = ghostTrace.HitPosition.z;
		}
		
		// 5. THE PUSH-OUT (The "Kissing Distance")
		// CRITICAL: This MUST match Terry's actual collision radius + 1f safety margin
		// If Terry's collision radius is 14, this should be 15f
		// Too small = Terry clips into wall → physics ejects him onto deck
		// Too large = Terry positioned over empty space → falls past transition
		// Current bodyGirth suggests radius ~8, but check actual collider in editor!
		float collisionRadius = bodyGirth; // TODO: Verify Terry's actual collision radius in s&box editor
		float pushOutDistance = collisionRadius + 7f; // Adjust this if Terry still clips or overshoots
		Vector3 snapPos = ghostTrace.HitPosition + (flatNormal * pushOutDistance);

		// Apply the horizontal snap, let gravity handle the Z
		GameObject.WorldPosition = new Vector3( snapPos.x, snapPos.y, GameObject.WorldPosition.z );
		
		// 6. THE VELOCITY REDIRECT: Keep velocity in the vertical plane defined by the wall normal
		// Project velocity onto the vertical plane (removes horizontal drift)
		velocity = Vector3.VectorPlaneProject( velocity, flatNormal );
		
		// 7. NEVERSOFT ORIENTATION: Align UP vector to wall normal, maintain forward momentum
		// Don't force skater to look up/down - just keep them perpendicular to the wall
		Rotation targetRotation = FromToRotation( realRotation.Up, flatNormal ) * realRotation;
		realRotation = Rotation.Slerp( realRotation, targetRotation, 10f * Time.Delta );
	}
	else
	{
		// Ghost trace missed - we've left the ramp area
		Flags.Clear( SkaterFlag.VertAir );
		// Log.Info( $"[GHOST] Lost ramp - trace missed" );
		wasGlassTubeEngaged = false;
	}
}

void HandleWallBounce( Vector3 wallNormal )
	{
		Log.Info( $"[WALL BOUNCE] Hit wall | Speed: {velocity.Length:F1} | Normal: {wallNormal}" );
		
		// 1. Preserve vertical velocity (prevent wall-jump exploits)
		float verticalVel = velocity.z;
		
		// 2. Calculate impact angle using dot product
		Vector3 facingDir = realRotation.Forward;
		float dotRightNormal = Vector3.Dot( realRotation.Right, wallNormal );
		float impactAngle = MathF.Acos( MathF.Max( -1f, MathF.Min( 1f, dotRightNormal ) ) ) * (180f / MathF.PI);
		
		if ( impactAngle > 90f )
			impactAngle -= 180f;
		
		float absImpactAngle = MathF.Abs( impactAngle );
		
		Log.Info( $"[WALL BOUNCE] Impact angle: {absImpactAngle:F1}°" );
		
		// 3. Project velocity to wall plane (slide along wall instead of stopping)
		Vector3 horizontalVel = new Vector3( velocity.x, velocity.y, 0 );
		Vector3 wallNormalFlat = new Vector3( wallNormal.x, wallNormal.y, 0 ).Normal;
		
		// Remove component going INTO the wall
		float perpendicularComponent = Vector3.Dot( horizontalVel, wallNormalFlat );
		horizontalVel -= wallNormalFlat * perpendicularComponent;
		
		// 4. Add 10% bounce-back push away from wall
		horizontalVel += wallNormalFlat * (horizontalVel.Length * WallBouncePushback);
		
		// 5. Speed reduction based on impact angle (perpendicular hits slow you more)
		float minAngle = WallBounceDontSlowAngle;
		if ( absImpactAngle > minAngle )
		{
			float speedBeforeImpact = velocity.Length;
			
			// Scale velocity based on angle (0 to 1 range)
			float angleRange = absImpactAngle - minAngle;
			angleRange /= (90f - minAngle); // Normalize to 0..1
			angleRange = 1.0f - angleRange; // Invert (stop at 90°)
			
			horizontalVel *= angleRange;
			
			Log.Info( $"[WALL BOUNCE] Speed reduction: {speedBeforeImpact:F1} -> {horizontalVel.Length:F1} (factor: {angleRange:F2})" );
		}
		
		// 6. Restore vertical velocity
		velocity = new Vector3( horizontalVel.x, horizontalVel.y, verticalVel );
		
		// 7. Rotate skater away from wall
		float turnAngle = impactAngle * WallBounceAngleMultiplier;
		realRotation *= Rotation.FromYaw( turnAngle );
		
		// 8. Nudge away from wall to prevent sticking
		GameObject.WorldPosition += wallNormalFlat * 2f;
		
		Log.Info( $"[WALL BOUNCE] Final velocity: {velocity} | Turned: {turnAngle:F1}°" );
	}

	// Helper: Project vector onto a plane defined by its normal
	Vector3 ProjectToPlane( Vector3 vector, Vector3 planeNormal )
	{
		float distance = Vector3.Dot( vector, planeNormal );
		return vector - (planeNormal * distance);
	}
}

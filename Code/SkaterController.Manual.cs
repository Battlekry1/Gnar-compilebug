using Sandbox;
using System;

namespace Gnar;

public partial class SkaterController
{
	private class ManualState : ISkaterState
	{
		private bool _exitedViaBail = false;

		public bool CanEnter( SkaterController ctx ) => true;

		public void OnEnter( SkaterController ctx )
		{
			_exitedViaBail = false;

			// ── Carry-over lean velocity ──────────────────────────────────────────
			if ( ctx._manualLeanDir != 0f )
			{
				ctx._manualLeanDir *= ctx.LeanDirRepeatMult;
				float minVel = ctx.LeanDirRepeatMin;
				if ( MathF.Abs( ctx._manualLeanDir ) < minVel )
					ctx._manualLeanDir = minVel * MathF.Sign( ctx._manualLeanDir );
			}
			else
			{
				ctx._manualLeanDir = ctx.LeanDirRepeatMin * (Random.Shared.Next( 2 ) == 0 ? 1f : -1f);
			}

			// ── Carry-over lean position ──────────────────────────────────────────
			ctx._manualLean *= ctx.LeanRepeatMult;

			// ── Apply leftover cheese to initial lean ─────────────────────────────
			float leanSign = ctx._manualLean != 0f
				? MathF.Sign( ctx._manualLean )
				: MathF.Sign( ctx._manualLeanDir );
			ctx._manualLean += ctx._manualCheese * leanSign;

			// Hard-bail guard: cheese alone must not exceed the bail threshold
			if ( MathF.Abs( ctx._manualLean ) > ctx.LeanBailAngle )
			{
				ctx._manualLean    = ctx.LeanBailAngle * 0.9f * MathF.Sign( ctx._manualLean );
				ctx._manualLeanDir = MathF.Sign( ctx._manualLeanDir ) * ctx.LeanBailAngle;
			}

			// ── Reset cheese to initial value (starts decaying this manual) ───────
			ctx._manualCheese = ctx.CheeseInitial;

			// ── Reset safe-period guard ────────────────────────────────────────────
			ctx._balanceSafeTimer = 0f;
			ctx._balanceReleased  = false;
		}

		public void OnExit( SkaterController ctx )
		{
			if ( _exitedViaBail )
			{
				// Wipe manual balance history — next manual starts clean
				ctx._manualLean    = 0f;
				ctx._manualLeanDir = 0f;
				ctx._manualTime    = 0f;
				ctx._manualCheese  = 0f;
			}
			// Otherwise: lean, velocity, time, and cheese carry over (THUG behaviour).
		}

		public void OnFixedUpdate( SkaterController ctx )
		{
			// ── JUMP OUT ─────────────────────────────────────────────────────────
			if ( ctx.shouldJump )
			{
				float usedStrength = ctx.currentJumpStrength;
				ctx.velocity += Vector3.Up * ctx.JumpForce * usedStrength;
				ctx.hasJumped = true;
				ctx.currentJumpStrength = ctx.JumpStrengthMinimum;
				ctx.GameObject.WorldPosition += ctx.groundNormal * 2f;
				ctx.SetState( SkaterState.Air );
				return;
			}

			// ── 1. FRICTION ──────────────────────────────────────────────────────
			float speed = ctx.velocity.Length;
			speed -= ctx.ManualFriction * Time.Delta;
			if ( speed <= 0f )
			{
				ctx.velocity = Vector3.Zero;
				ctx.SetState( SkaterState.Ground );
				return;
			}
			ctx.velocity = ctx.velocity.Normal * speed;

			// ── 2. SPEED BAIL ────────────────────────────────────────────────────
			if ( speed < ctx.ManualMinSpeed )
			{
				ctx.SetState( SkaterState.Ground );
				return;
			}

			// ── 3. STEERING ──────────────────────────────────────────────────────
			// Left/Right still turns the skater during a manual (THUG allows this).
			if ( MathF.Abs( ctx.steer ) > 0.01f && ctx.velocity.Length > 10f )
			{
				float turnAmount = ctx.steer * ctx.SteerSpeed * Time.Delta;
				ctx.realRotation *= Rotation.FromYaw( turnAmount );
				ctx.velocity = Rotation.FromYaw( turnAmount ) * ctx.velocity;
			}

			// ── 4. BALANCE PHYSICS (THUG inverted pendulum) ──────────────────────
			ctx._manualTime       += Time.Delta;
			ctx._balanceSafeTimer += Time.Delta;

			if ( ctx._balanceSafeTimer >= ctx.BalanceSafePeriod )
				ctx._balanceReleased = true;

			float instability = ctx.InstabilityBase + ctx._manualTime * ctx.InstabilityRate;
			float k           = Time.Delta * 60f; // normalise to 60 Hz

			// Term 1 — self-reinforcing fall (inverted pendulum defining property).
			ctx._manualLean += ctx._manualLean * ctx.LeanGravity * instability * k;

			// Term 2 — velocity contribution.
			ctx._manualLean += ctx._manualLeanDir * instability * k;

			// ── 5. BALANCE INPUT (Forward/Backward axis) ──────────────────────────
			// Manual: Backward counters negative lean, Forward counters positive lean.
			// Nose Manual: axes are flipped.
			bool buttonADown = ctx._isNoseManual ? ctx.pushForward : ctx.brake;
			bool buttonBDown = ctx._isNoseManual ? ctx.brake : ctx.pushForward;

			if ( !buttonADown && !buttonBDown )
				ctx._balanceReleased = true;

			bool inSafePeriod = ctx._balanceSafeTimer < ctx.BalanceSafePeriod;

			if ( buttonADown && ctx._balanceReleased )
			{
				bool  wrongDir = ctx._manualLean < 0f;
				float mult     = (wrongDir && inSafePeriod)
					? MathF.Max( 0f, MathF.Min( 1f, ctx._balanceSafeTimer / ctx.BalanceSafePeriod ) )
					: 1f;
				ctx._manualLeanDir -= ctx.LeanAcceleration * mult * k;
			}
			else if ( buttonBDown && ctx._balanceReleased )
			{
				bool  wrongDir = ctx._manualLean > 0f;
				float mult     = (wrongDir && inSafePeriod)
					? MathF.Max( 0f, MathF.Min( 1f, ctx._balanceSafeTimer / ctx.BalanceSafePeriod ) )
					: 1f;
				ctx._manualLeanDir += ctx.LeanAcceleration * mult * k;
			}
			else
			{
				float leanSign = ctx._manualLeanDir != 0f ? MathF.Sign( ctx._manualLeanDir ) : 1f;
				if ( MathF.Abs( ctx._manualLeanDir ) < ctx.LeanMinSpeed )
					ctx._manualLeanDir = Random.Shared.NextSingle() * ctx.LeanMinSpeed * leanSign;
				else
					ctx._manualLeanDir += Random.Shared.NextSingle() * ctx.LeanRandomSpeed * 0.04f * leanSign;
			}

			// ── 6. CHEESE DECAY ──────────────────────────────────────────────────
			if ( ctx._manualCheese > 0f )
			{
				ctx._manualCheese -= ctx.CheeseInitial / ctx.CheeseDecayTime * Time.Delta;
				ctx._manualCheese  = MathF.Max( 0f, ctx._manualCheese );
			}

			// ── 7. BALANCE THRESHOLD CHECKS ──────────────────────────────────────
			// Regular Manual  (nose up / tail down):
			//   Lean positive → nose falls → BAIL (+threshold)
			//   Lean negative → nose too high, tail scrapes → LAND (-threshold)
			// Nose Manual (nose down / tail up):
			//   Lean negative → tail too high → BAIL (-threshold)
			//   Lean positive → nose scrapes, lands on wheels → LAND (+threshold)
			if ( !ctx._isNoseManual )
			{
				if ( ctx._manualLean > ctx.LeanBailAngle )
				{
					_exitedViaBail = true;
					ctx.SetState( SkaterState.Bail );
					return;
				}
				if ( ctx._manualLean < -ctx.LeanBailAngle )
				{
					ctx.SetState( SkaterState.Ground );
					return;
				}
			}
			else
			{
				if ( ctx._manualLean < -ctx.LeanBailAngle )
				{
					_exitedViaBail = true;
					ctx.SetState( SkaterState.Bail );
					return;
				}
				if ( ctx._manualLean > ctx.LeanBailAngle )
				{
					ctx.SetState( SkaterState.Ground );
					return;
				}
			}

			// ── 8. GROUND MOVEMENT (SkateHelper collision) ───────────────────────
			var pushVelocity = ctx.velocity.Dot( ctx.groundNormal );
			if ( pushVelocity < 0 )
				ctx.velocity -= ctx.groundNormal * pushVelocity;

			var helper = new SkateHelper( ctx.Scene, ctx.GameObject, ctx.GameObject.WorldPosition, ctx.velocity );
			helper.MaxStandableAngle = 75f;

			float girth = ctx.bodyGirth;
			Vector3 mins = new Vector3( -girth, -girth, 0 ) + ctx.realRotation.Up * 15f;
			Vector3 maxs = new Vector3( +girth, +girth, 10f ) + ctx.realRotation.Up * 15f;
			helper.Trace = helper.Trace.Size( mins, maxs );

			if ( helper.TryMove( Time.Delta, false ) > 0 )
			{
				ctx.GameObject.WorldPosition = helper.Position;
				ctx.velocity = helper.Velocity;
			}

			// ── 9. LEAVE-DETECTION (exit to Air if ground disappears) ────────────
			var leaveStart = ctx.GameObject.WorldPosition + ctx.groundNormal * 15f;
			var leaveEnd   = ctx.GameObject.WorldPosition - ctx.groundNormal * 20f;
			var leaveTrace = ctx.Scene.Trace.Sphere( 4f, leaveStart, leaveEnd )
				.IgnoreGameObjectHierarchy( ctx.GameObject )
				.Run();

			if ( !leaveTrace.Hit || leaveTrace.StartedSolid )
			{
				ctx.SetState( SkaterState.Air );
				return;
			}

			// Still grounded — update stored normal + snap
			ctx.groundNormal = leaveTrace.Normal;
			ctx.lastSurfaceAngle = Vector3.GetAngle( leaveTrace.Normal, Vector3.Up );
			ctx.GameObject.WorldPosition = leaveTrace.HitPosition + leaveTrace.Normal * 1f;
		}
	}

}

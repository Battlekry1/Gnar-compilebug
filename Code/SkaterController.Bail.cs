using System;
using Sandbox;

namespace Gnar;

public partial class SkaterController
{
	private class BailState : ISkaterState
	{
		private float _timer;

		public bool CanEnter( SkaterController ctx ) => true;

		public void OnEnter( SkaterController ctx )
		{
			_timer = 0f;
			ctx._bailVisualPitch = 0f;   // Always start the topple from upright
			ctx.isRolling        = false;
			ctx.currentCoyoteTime = 0f; // Block coyote-jump escape from bail
			ctx.Flags.Set( SkaterFlag.Bailing );
			ctx.Audio?.StopRolling();
			ctx.Audio?.StopGrinding();
			ctx.Audio?.PlayBail();
		}

		public void OnExit( SkaterController ctx )
		{
			ctx.Flags.Clear( SkaterFlag.Bailing );
		}

		public void OnFixedUpdate( SkaterController ctx )
		{
			_timer += Time.Delta;

			// ── FRICTION ─────────────────────────────────────────────────────────
			// Heavy braking force — mirrors THUG's IS_BAILING forcing rolling
			// friction to apply regardless of autokick state.
			float speed = ctx.velocity.Length;
			if ( speed > 0f )
			{
				speed -= ctx.BailFriction * Time.Delta;
				speed  = MathF.Max( speed, 0f );
				ctx.velocity = speed < 1f ? Vector3.Zero : ctx.velocity.Normal * speed;
			}

			// ── MOVEMENT ─────────────────────────────────────────────────────────
			// Slide across the ground surface using the same Quake-style sweep helper.
			var helper = new SkateHelper( ctx.Scene, ctx.GameObject, ctx.GameObject.WorldPosition, ctx.velocity );
			helper.MaxStandableAngle = 75f;

			float   girth = ctx.bodyGirth;
			Vector3 mins  = new Vector3( -girth, -girth, 0f   ) + Vector3.Up * 15f;
			Vector3 maxs  = new Vector3( +girth, +girth, 10f  ) + Vector3.Up * 15f;
			helper.Trace  = helper.Trace.Size( mins, maxs );

			if ( helper.TryMove( Time.Delta, false ) > 0 )
			{
				ctx.GameObject.WorldPosition = helper.Position;
				ctx.velocity = helper.Velocity;
			}

			// ── RECOVERY ─────────────────────────────────────────────────────────
			// After BailDuration the skater stands back up at a full stop.
			if ( _timer >= ctx.BailDuration )
			{
				ctx.velocity = Vector3.Zero;
				ctx.SetState( SkaterState.Ground );
			}
		}
	}
}

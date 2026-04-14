using System;
using Sandbox;

namespace Gnar
{
	/// <summary>
	/// Quake/Source Engine velocity clipping algorithm for smooth surface sliding.
	/// Used to project velocity along collision surfaces instead of stopping.
	/// </summary>
	public struct VelocityClipPlanes : IDisposable
	{
		public int Max => 5;
		
		private Vector3[] planes;
		private int numPlanes;
		private Vector3 originalVelocity;
		
		public VelocityClipPlanes( Vector3 velocity )
		{
			planes = new Vector3[5];
			numPlanes = 0;
			originalVelocity = velocity;
		}
		
		public void StartBump( Vector3 velocity )
		{
			originalVelocity = velocity;
		}
		
		public bool TryAdd( Vector3 normal, ref Vector3 velocity, float bounce )
		{
			if ( numPlanes >= Max )
				return false;
			
			// Clip velocity to the plane
			velocity = ClipVelocity( velocity, normal, 1.0f + bounce );
			
			// If velocity is very small, stop
			if ( velocity.LengthSquared < 0.1f )
				return false;
			
			// Check against all existing planes
			for ( int i = 0; i < numPlanes; i++ )
			{
				if ( velocity.Dot( planes[i] ) >= 0.1f )
					continue;
				
				// Clip to this plane too
				velocity = ClipVelocity( velocity, planes[i], 1.0f );
				
				// Check if we're in a corner (velocity being clipped by two planes)
				if ( velocity.Dot( planes[i] ) >= 0 )
					continue;
				
				// We're in a corner - calculate the crease direction
				Vector3 dir = Vector3.Cross( normal, planes[i] ).Normal;
				float d = dir.Dot( velocity );
				velocity = dir * d;
				
				// Check against all planes again
				for ( int j = 0; j < numPlanes; j++ )
				{
					if ( j == i )
						continue;
					
					if ( velocity.Dot( planes[j] ) >= 0.1f )
						continue;
					
					// We're stuck, stop moving
					velocity = Vector3.Zero;
					return false;
				}
			}
			
			// Add this plane to the list
			planes[numPlanes] = normal;
			numPlanes++;
			
			return true;
		}
		
		private Vector3 ClipVelocity( Vector3 velocity, Vector3 normal, float overbounce )
		{
			float backoff = velocity.Dot( normal ) * overbounce;
			Vector3 change = normal * backoff;
			
			Vector3 result = velocity - change;
			
			// Prevent tiny movements
			if ( Math.Abs( result.x ) < 0.1f ) result = result.WithX( 0 );
			if ( Math.Abs( result.y ) < 0.1f ) result = result.WithY( 0 );
			if ( Math.Abs( result.z ) < 0.1f ) result = result.WithZ( 0 );
			
			return result;
		}
		
		public void Dispose()
		{
			// Nothing to dispose, but required for 'using' statement
		}
	}

	/// <summary>
	/// This is the HL2 style movement. If moving from position using Velocity results
	/// in a collision velocity will be changed to slide across the surface where 
	/// appropriate. Position will be updated to the optimal position.
	/// 
	///  This is coded to be simple on purpose. It's enough to get your started. Once you
	///	 reach the point where it's lacking you should copy and paste it into your project
	///	 and specialize to your needs.
	/// 
	/// Give it a position and velocity, set the Trace up how you want to 
	/// use it, then you're good to go.
	/// 
	/// </summary>
	public struct SkateHelper
	{
		//
		// Inputs and Outputs
		//
		public Vector3 Position;
		public Vector3 Velocity;
		public bool HitWall;
		public bool HitFloor;
		public Vector3 HitNormal;

		//
		// Config
		//	
		public float GroundBounce;
		public float WallBounce;
		public float MaxStandableAngle;
		public SceneTrace Trace;

		public GameObject Myself;
		public Scene Scene;

		/// <summary>
		/// Create the movehelper and initialize it with the default settings. 
		/// You can change Trace and MaxStandableAngle after creation.
		/// </summary>
		/// <example>
		/// var move = new SkateHelper( scene, gameObject, Position, Velocity )
		/// </example>
		public SkateHelper( Scene scene, GameObject myself, Vector3 position, Vector3 velocity, params string[] solidTags ) : this()
		{
			Velocity = velocity;
			Position = position;
			GroundBounce = 0.0f;
			WallBounce = 0.0f;
			MaxStandableAngle = 75.0f;
			Myself = myself;
			Scene = scene;

			Trace = scene.Trace.Ray( Vector3.Zero, Vector3.Zero )
							.WithAnyTags( solidTags )
							.IgnoreGameObjectHierarchy( myself );
		}

		/// <summary>
		/// Create the movehelper and initialize it with the default settings. 
		/// You can change Trace and MaxStandableAngle after creation.
		/// </summary>
		/// <example>
		/// var move = new SkateHelper( scene, gameObject, Position, Velocity )
		/// </example>
		public SkateHelper( Scene scene, GameObject myself, Vector3 position, Vector3 velocity ) : this( scene, myself, position, velocity, "solid", "playerclip", "player", "passbullets", "unskateable", "skateable", "vert", "wall" )
		{

		}

		/// <summary>
		/// Trace this from one position to another
		/// </summary>
		public SceneTraceResult TraceFromTo( Vector3 start, Vector3 end )
		{
			return Trace.FromTo( start, end ).Run();
		}

		/// <summary>
		/// Trace this from its current Position to a delta
		/// </summary>
		public SceneTraceResult TraceDirection( Vector3 down )
		{
			return TraceFromTo( Position, Position + down );
		}

		/// <summary>
		/// Try to move to the position. Will return the fraction of the desired velocity that we travelled.
		/// Position and Velocity will be what we recommend using.
		/// </summary>
		public float TryMove( float timestep, bool inAir )
		{
			var timeLeft = timestep;
			float travelFraction = 0;
			HitWall = false;
			HitFloor = false;
			using var moveplanes = new VelocityClipPlanes( Velocity );

			for ( int bump = 0; bump < moveplanes.Max; bump++ )
			{
				
				if ( Velocity.Length.AlmostEqual( 0.0f ) )
					break;

				var pm = TraceFromTo( Position, Position + Velocity * timeLeft );

				if ( bump == 0 && pm.Hit)
				{
					if ( pm.Normal.Angle( Vector3.Up ) >= MaxStandableAngle )
					{
						HitWall = true;
						if ( !inAir && (pm.Tags.Contains( "skateable" ) || pm.Tags.Contains( "vert" )) )
						{
							HitWall = false;
							HitFloor = true;
						}
					}
					else
						HitFloor = true;
				}

				travelFraction += pm.Fraction;

				if ( pm.Fraction > 0.03125f )
				{
					Position = pm.EndPosition + pm.Normal * 0.001f;

					if ( pm.Fraction == 1 )
						break;

					moveplanes.StartBump( Velocity );
				}


				if ( travelFraction == 0 )
					Position += pm.Normal * Time.Delta;
				if (bump == 0 && pm.Hit)
					HitNormal = pm.Normal;
				

				if ( bump == 0 && pm.Hit && pm.Tags.Contains( "unskateable" ) )
				{
					HitWall = true;
				}

				timeLeft -= timeLeft * pm.Fraction;

				if ( !moveplanes.TryAdd( pm.Normal, ref Velocity, IsFloor( pm ) ? GroundBounce : WallBounce ) )
					break;
			}
			
			if ( travelFraction == 0 )
			{
				// Preserve upward momentum when fully pinched (e.g. hull snags the hard 90°
				// seam between Collider_Vert and Collider_Deck on a QpBuilder lip).
				// Only kill horizontal so the skater slides up past the corner rather than
				// stopping dead in mid-air. When moving downward/flat, zero everything.
				if ( Velocity.z > 0 )
					Velocity = Velocity.WithX( 0 ).WithY( 0 );
				else
					Velocity = 0;
			}

			return travelFraction;
		}

		/// <summary>
		/// Return true if this is the trace is a floor. Checks hit and normal angle.
		/// </summary>
		public bool IsFloor( SceneTraceResult tr )
		{
			return tr.Hit && tr.Normal.Angle( Vector3.Up ) < MaxStandableAngle;
		}

		/// <summary>
		/// Apply an amount of friction to the velocity
		/// </summary>
		public void ApplyFriction( float frictionAmount, float delta )
		{
			float StopSpeed = 100.0f;

			var speed = Velocity.Length;
			if ( speed < 0.1f ) return;

			// Bleed off some speed, but if we have less than the bleed
			//  threshold, bleed the threshold amount.
			float control = (speed < StopSpeed) ? StopSpeed : speed;

			// Add the amount to the drop amount.
			var drop = control * delta * frictionAmount;

			// scale the velocity
			float newspeed = speed - drop;
			if ( newspeed < 0 ) newspeed = 0;
			if ( newspeed == speed ) return;

			newspeed /= speed;
			Velocity *= newspeed;
		}

		/// <summary>
		/// Move our position by this delta using trace. If we hit something we'll stop, 
		/// we won't slide across it nicely like TryMove does.
		/// </summary>
		public SceneTraceResult TraceMove( Vector3 delta )
		{
			var tr = TraceFromTo( Position, Position + delta );
			Position = tr.EndPosition;
			return tr;
		}

		/// <summary>
		/// Like TryMove but will also try to step up if it hits a wall
		/// </summary>
		public float TryMoveWithStep( float timeDelta, float stepsize, bool inair )
		{
			var startPosition = Position;

			// Make a copy of us to stepMove
			var stepMove = this;

			// Do a regular move
			var fraction = TryMove( timeDelta, inair );

			// If it got all the way then that's cool, use it
			//if ( fraction.AlmostEqual( 0 ) )
			//	return fraction;

			// Move up (as much as we can)
			stepMove.TraceMove( Vector3.Up * stepsize );

			// Move across (using existing velocity)
			var stepFraction = stepMove.TryMove( timeDelta, inair );

			// Move back down
			var tr = stepMove.TraceMove( Vector3.Down * stepsize );

			// if we didn't land on something, return
			if ( !tr.Hit ) return fraction;

			// If we landed on a wall then this is no good
			if ( tr.Normal.Angle( Vector3.Up ) > MaxStandableAngle )
				return fraction;

			// if the original non stepped attempt moved further use that
			if ( startPosition.Distance( Position.WithZ( startPosition.z ) ) > startPosition.Distance( stepMove.Position.WithZ( startPosition.z ) ) )
				return fraction;

			// step move moved further, copy its data to us
			Position = stepMove.Position;
			Velocity = stepMove.Velocity;
			HitWall = stepMove.HitWall;

			return stepFraction;
		}

		/// <summary>
		/// Test whether we're stuck, and if we are then unstuck us
		/// </summary>
		/// <returns></returns>
		public bool TryUnstuck()
		{
			var tr = TraceFromTo( Position, Position );
			if ( !tr.StartedSolid ) return true;

			return Unstuck();
		}

		/// <summary>
		/// We're inside something solid, lets try to get out of it.
		/// </summary>
		bool Unstuck()
		{

			//
			// Try going straight up first, people are most of the time stuck in the floor
			//
			for ( int i = 1; i < 20; i++ )
			{
				var tryPos = Position + Vector3.Up * i;

				var tr = TraceFromTo( tryPos, Position );
				if ( !tr.StartedSolid )
				{
					Position = tryPos + tr.Direction.Normal * (tr.Distance - 0.5f);
					Velocity = 0;
					return true;
				}
			}

			//
			// Then fuck it, we got to get unstuck some how, try random shit
			//
			for ( int i = 1; i < 100; i++ )
			{
				var tryPos = Position + Vector3.Random * i;

				var tr = TraceFromTo( tryPos, Position );
				if ( !tr.StartedSolid )
				{
					Position = tryPos + tr.Direction.Normal * (tr.Distance - 0.5f);
					Velocity = 0;
					return true;
				}
			}

			return false;
		}
	}
}

using Sandbox;

namespace Gnar;

/// <summary>
/// Abstract base class for all player states (Skating, Walking, Driving, etc.).
/// Each state owns its own update logic and communicates back to the controller.
/// </summary>
public abstract class PlayerState
{
	protected GnarPlayerController Controller;

	public PlayerState( GnarPlayerController controller )
	{
		Controller = controller;
	}

	/// <summary>Called once when this state becomes active.</summary>
	public virtual void Enter() { }

	/// <summary>Called once when this state is being replaced.</summary>
	public virtual void Exit() { }

	/// <summary>Called every frame tick.</summary>
	public virtual void Update() { }

	/// <summary>Called every physics tick.</summary>
	public virtual void FixedUpdate() { }
}

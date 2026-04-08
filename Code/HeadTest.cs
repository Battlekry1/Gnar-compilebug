using Sandbox;

namespace Gnar;

public sealed class HeadTest : Component
{
	public SkinnedModelRenderer HazzyRenderer { get; set; }

	protected override void OnUpdate()
	{
		// Nuclear search: scan the entire scene every frame until found.
		if ( HazzyRenderer == null )
		{
			foreach ( var r in Scene.GetAllComponents<SkinnedModelRenderer>() )
			{
				HazzyRenderer = r;
				break;
			}
		}

		if ( HazzyRenderer == null )
		{
			Log.Warning( "HeadTest: STILL NULL! You might have a regular ModelRenderer instead of a SkinnedModelRenderer!" );
			return;
		}

		Vector3 skyTarget = HazzyRenderer.GameObject.WorldPosition
			+ HazzyRenderer.GameObject.WorldRotation.Forward * 500f
			+ Vector3.Up * 200f;

		HazzyRenderer.SetLookDirection( "LookAt", skyTarget );
		HazzyRenderer.Set( "look_at_weight", 1.0f );
	}
}

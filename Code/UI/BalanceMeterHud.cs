using Sandbox;

namespace Gnar;

/// <summary>
/// Attaches the BalanceMeter PanelComponent to the camera's ScreenPanel so it
/// renders as a screen-space overlay. Add this component to any persistent
/// GameObject and wire up the Controller property in the editor.
/// </summary>
public class BalanceMeterHud : Component
{
	[Property] public GnarPlayerController Controller { get; set; }

	private BalanceMeter _meter;

	protected override void OnStart()
	{
		if ( Controller == null )
		{
			Log.Warning( "[BalanceMeterHud] Controller not assigned." );
			return;
		}

		var camera = Scene.GetAllComponents<CameraComponent>().FirstOrDefault();
		if ( camera == null )
		{
			Log.Warning( "[BalanceMeterHud] No CameraComponent found in scene." );
			return;
		}

		// ScreenPanel renders any PanelComponents attached to the same GameObject.
		camera.Components.GetOrCreate<ScreenPanel>();

		// BalanceMeter is a PanelComponent — lives alongside ScreenPanel on the camera GO.
		_meter = camera.Components.GetOrCreate<BalanceMeter>();
	}

	protected override void OnUpdate()
	{
		if ( _meter == null ) return;
		// Resolve SkatingState each frame — handles state transitions cleanly.
		_meter.Controller = Controller?.CurrentState as SkatingState;
	}

	protected override void OnDestroy()
	{
		_meter?.Destroy();
	}
}

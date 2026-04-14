using System.Collections.Generic;
using Sandbox;

namespace Gnar;

// All top-level states — mirrors THUG's EStateType enum.
// Vert is NOT a state; it lives as flags on Ground and Air (see SkaterFlag).
public enum SkaterState
{
	Ground,
	Air,
	Grind,
	Bail,   // Crash/wipeout state
	Manual, // Manual / Nose Manual (ground balance trick)
	Wall,      // Wall-ride state
	WallPlant, // Wall-plant freeze frame (brief hang before launching off)
	Lip,       // Stub: lip trick (future)
}

// Sub-state conditions — mirrors THUG's CTimestampedFlag system.
// Use Flags.TimeSince(flag) for cooldown guards (e.g. rerail, wall-ride delay).
public enum SkaterFlag
{
	JustLanded,      // Frame we touched down — use TimeSince for landing window checks
	OlliedFromRail,  // Prevents immediate re-rail after grinding ollie
	TrackingVert,    // On a vert surface (Ground state) or locked to vert wall (Air state)
	VertAir,         // Ghost algorithm active — skater is in VERT_AIR above a quarter pipe
	Bailing,         // Crash/bail state — prevents trick inputs
}

// Timestamped flag bag — direct port of Neversoft's CTimestampedFlag pattern.
// All reads are safe even for flags that were never set (TimeSince returns float.MaxValue).
public class SkaterFlags
{
	private readonly Dictionary<SkaterFlag, float> _flags = new();

	public void Set( SkaterFlag flag ) => _flags[flag] = Time.Now;
	public void Clear( SkaterFlag flag ) => _flags.Remove( flag );
	public bool Has( SkaterFlag flag ) => _flags.ContainsKey( flag );
	public float TimeSince( SkaterFlag flag ) => Has( flag ) ? Time.Now - _flags[flag] : float.MaxValue;
	public void ClearAll() => _flags.Clear();
}

// One handler object per state — OnFixedUpdate contains all per-frame physics for that state.
// CanEnter() holds all guard logic (pull model, same as THUG's will_take_rail()).
public interface ISkaterState
{
	bool CanEnter( SkaterController ctx );
	void OnEnter( SkaterController ctx );
	void OnExit( SkaterController ctx );
	void OnFixedUpdate( SkaterController ctx );
}

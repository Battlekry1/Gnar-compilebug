using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Defines the type of geometry generated on each face of the modular piece.
/// </summary>
public enum FaceType
{
	FlatWall, // Standard 90-degree vertical wall
	Bank,     // Straight linear slope
	Kicker,   // Curved Quadratic Bezier transition
	Stairs,   // Procedural stair steps
	None      // Blank — used when snapped flush to a neighbor
}

/// <summary>
/// One unified builder that generates Kickers, Funboxes, Ledges, Manual Pads —
/// anything — by mixing face types on each of the 4 sides of a central deck.
/// 
/// Mathematically:
///   Kicker   = DeckSize.x ≈ 0, one side = Kicker, rest = None
///   Ledge    = DeckSize.z tall, DeckSize.y thin, sides = FlatWall
///   Funbox   = mixed Banks/Kickers on opposing faces
///   ManualPad= FlatWall all around, low DeckSize.z
/// </summary>
[Title( "Gnar Modular Builder" ), Category( "Gnar Tools" )]
public sealed class GnarModularBuilder : Component, Component.ExecuteInEditor
{
	// ==========================================
	// 1. INSPECTOR PROPERTIES
	// ==========================================

	[Property, Group( "Core Deck" )]
	public Vector3 DeckSize { get; set; } = new Vector3( 100, 100, 40 ); // Length (X), Width (Y), Height (Z)

	[Property, Group( "Core Deck" ), Range( 5, 30 )]
	public int CurveSegments { get; set; } = 12; // Resolution for Kicker curves

	[Property, Group( "Materials" )]
	public Material DeckMaterial { get; set; }

	[Property, Group( "Materials" )]
	public Material RampMaterial { get; set; }

	// -- North Face (forward / +X) --
	[Property, Group( "North Face" )] public FaceType North { get; set; } = FaceType.Bank;
	[Property, Group( "North Face" )] public float NorthExtension { get; set; } = 100f;
	[Property, Group( "North Face" )] public float NorthHeightOffset { get; set; } = 0f;

	// -- South Face (backward / -X) --
	[Property, Group( "South Face" )] public FaceType South { get; set; } = FaceType.FlatWall;
	[Property, Group( "South Face" )] public float SouthExtension { get; set; } = 0f;
	[Property, Group( "South Face" )] public float SouthHeightOffset { get; set; } = 0f;

	// -- East Face (right / +Y) --
	[Property, Group( "East Face" )] public FaceType East { get; set; } = FaceType.FlatWall;
	[Property, Group( "East Face" )] public float EastExtension { get; set; } = 0f;
	[Property, Group( "East Face" )] public float EastHeightOffset { get; set; } = 0f;

	// -- West Face (left / -Y) --
	[Property, Group( "West Face" )] public FaceType West { get; set; } = FaceType.FlatWall;
	[Property, Group( "West Face" )] public float WestExtension { get; set; } = 0f;
	[Property, Group( "West Face" )] public float WestHeightOffset { get; set; } = 0f;

	// ==========================================
	// 2. TRIGGER REBUILDS ON CHANGE
	// ==========================================

	protected override void OnValidate()
	{
		if ( !Active ) return;
		GenerateGnarMesh();
	}

	protected override void OnStart()
	{
		GenerateGnarMesh();
	}

	[Button( "Rebuild" )]
	public void GenerateGnarMesh()
	{
		if ( !GameObject.IsValid() || !Active ) return;

		// Neighbor detection may override face types to None so we don't draw
		// walls inside adjacent pieces. We work on local copies so the inspector
		// values are never mutated.
		FaceType northType = North;
		FaceType southType = South;
		FaceType eastType = East;
		FaceType westType = West;
		DetectAndSnapNeighbors( ref northType, ref southType, ref eastType, ref westType );

		var matDeck = DeckMaterial ?? Material.Load( "materials/default.vmat" );
		var matRamp = RampMaterial ?? Material.Load( "materials/default.vmat" );

		var deckVerts = new List<Vertex>();
		var deckIndices = new List<int>();
		var rampVerts = new List<Vertex>();
		var rampIndices = new List<int>();

		float hx = DeckSize.x * 0.5f; // half-length
		float hy = DeckSize.y * 0.5f; // half-width
		float hz = DeckSize.z;        // full height of the deck

		// -------------------------------------------------------
		// Step 1: Core Deck Box — fully closed (6 faces)
		// -------------------------------------------------------
		// Top face — skater rides this (normal = Up)
		AddQuad( deckVerts, deckIndices,
			new Vector3( -hx, -hy, hz ),
			new Vector3( -hx,  hy, hz ),
			new Vector3(  hx, -hy, hz ),
			new Vector3(  hx,  hy, hz ),
			Vector3.Up );

		// Bottom face (normal = Down — swap lr to flip winding)
		AddQuad( deckVerts, deckIndices,
			new Vector3(  hx,  hy, 0 ),
			new Vector3(  hx, -hy, 0 ),
			new Vector3( -hx,  hy, 0 ),
			new Vector3( -hx, -hy, 0 ),
			Vector3.Down );

		// North wall (+X, normal = Forward)
		AddQuad( deckVerts, deckIndices,
			new Vector3( hx,  hy, 0 ),
			new Vector3( hx, -hy, 0 ),
			new Vector3( hx,  hy, hz ),
			new Vector3( hx, -hy, hz ),
			Vector3.Forward );

		// South wall (-X, normal = Backward)
		AddQuad( deckVerts, deckIndices,
			new Vector3( -hx, -hy, 0 ),
			new Vector3( -hx,  hy, 0 ),
			new Vector3( -hx, -hy, hz ),
			new Vector3( -hx,  hy, hz ),
			Vector3.Backward );

		// East wall (+Y, normal = Right)
		AddQuad( deckVerts, deckIndices,
			new Vector3( -hx, hy, 0 ),
			new Vector3(  hx, hy, 0 ),
			new Vector3( -hx, hy, hz ),
			new Vector3(  hx, hy, hz ),
			Vector3.Right );

		// West wall (-Y, normal = Left)
		AddQuad( deckVerts, deckIndices,
			new Vector3(  hx, -hy, 0 ),
			new Vector3( -hx, -hy, 0 ),
			new Vector3(  hx, -hy, hz ),
			new Vector3( -hx, -hy, hz ),
			Vector3.Left );

		// -------------------------------------------------------
		// Step 2: Build each face
		// -------------------------------------------------------
		BuildFace( rampVerts, rampIndices, deckVerts, deckIndices,
			new Vector3( hx, 0, hz ),      // deck-edge midpoint
			new Vector3( 0, 1, 0 ),        // face's "width" axis
			new Vector3( 1, 0, 0 ),        // face's "outward" axis
			hy,
			northType, NorthExtension, NorthHeightOffset );

		BuildFace( rampVerts, rampIndices, deckVerts, deckIndices,
			new Vector3( -hx, 0, hz ),
			new Vector3( 0, -1, 0 ),
			new Vector3( -1, 0, 0 ),
			hy,
			southType, SouthExtension, SouthHeightOffset );

		BuildFace( rampVerts, rampIndices, deckVerts, deckIndices,
			new Vector3( 0, hy, hz ),
			new Vector3( 1, 0, 0 ),
			new Vector3( 0, 1, 0 ),
			hx,
			eastType, EastExtension, EastHeightOffset );

		BuildFace( rampVerts, rampIndices, deckVerts, deckIndices,
			new Vector3( 0, -hy, hz ),
			new Vector3( -1, 0, 0 ),
			new Vector3( 0, -1, 0 ),
			hx,
			westType, WestExtension, WestHeightOffset );

		// -------------------------------------------------------
		// Step 3: Bake into a Model
		// -------------------------------------------------------
		float maxExtension = MathF.Max( MathF.Max( NorthExtension, SouthExtension ),
		                                MathF.Max( EastExtension, WestExtension ) );
		float bboxPad = maxExtension + hz;
		var bounds = new BBox(
			new Vector3( -(hx + bboxPad), -(hy + bboxPad), 0 ),
			new Vector3( hx + bboxPad,    hy + bboxPad,    hz + bboxPad ) );

		var modelBuilder = new ModelBuilder();

		if ( deckIndices.Count > 0 )
		{
			var mesh = new Mesh( matDeck );
			mesh.CreateVertexBuffer( deckVerts.Count, Vertex.Layout, deckVerts );
			mesh.CreateIndexBuffer( deckIndices.Count, deckIndices );
			mesh.Bounds = bounds;
			modelBuilder.AddMesh( mesh );
			modelBuilder.AddCollisionMesh( deckVerts.Select( v => v.Position ).ToArray(), deckIndices.ToArray() );
		}

		if ( rampIndices.Count > 0 )
		{
			var mesh = new Mesh( matRamp );
			mesh.CreateVertexBuffer( rampVerts.Count, Vertex.Layout, rampVerts );
			mesh.CreateIndexBuffer( rampIndices.Count, rampIndices );
			mesh.Bounds = bounds;
			modelBuilder.AddMesh( mesh );
			modelBuilder.AddCollisionMesh( rampVerts.Select( v => v.Position ).ToArray(), rampIndices.ToArray() );
		}

		var finalModel = modelBuilder.Create();
		Components.GetOrCreate<ModelRenderer>().Model = finalModel;
		Components.GetOrCreate<ModelCollider>().Model = finalModel;
	}

	// ==========================================
	// 3. FACE GENERATION
	// ==========================================

	/// <summary>
	/// Generates one face of the modular piece.
	/// All geometry is expressed in LOCAL space relative to the component's Transform.
	///
	/// Parameters:
	///   edgeMid    — the midpoint of the deck's outer edge for this face (local space)
	///   widthAxis  — unit vector running along the deck edge (perpendicular to outward)
	///   outAxis    — unit vector pointing away from the center toward this face
	///   halfWidth  — half the edge length (in the widthAxis direction)
	/// </summary>
	private void BuildFace(
		List<Vertex> rampVerts, List<int> rampIndices,
		List<Vertex> wallVerts, List<int> wallIndices,
		Vector3 edgeMid, Vector3 widthAxis, Vector3 outAxis,
		float halfWidth,
		FaceType type, float extension, float heightOffset )
	{
		if ( type == FaceType.None ) return;

		// Top-left and top-right corners of the deck edge for this face
		Vector3 topLeft  = edgeMid - widthAxis * halfWidth;
		Vector3 topRight = edgeMid + widthAxis * halfWidth;
		float deckTop    = DeckSize.z;
		float floorZ     = 0f;

		switch ( type )
		{
			case FaceType.FlatWall:
				BuildFlatWall( wallVerts, wallIndices, topLeft, topRight, outAxis, widthAxis, halfWidth, floorZ, heightOffset );
				break;

			case FaceType.Bank:
				BuildBank( rampVerts, rampIndices, topLeft, topRight, outAxis, widthAxis, halfWidth, extension, deckTop, floorZ );
				break;

			case FaceType.Kicker:
				BuildKicker( rampVerts, rampIndices, topLeft, topRight, outAxis, widthAxis, halfWidth, extension, deckTop, floorZ );
				break;

			case FaceType.Stairs:
				BuildStairs( wallVerts, wallIndices, topLeft, topRight, outAxis, widthAxis, halfWidth, extension, deckTop, floorZ );
				break;
		}
	}

	// ========== FLAT WALL ==========
	private void BuildFlatWall(
		List<Vertex> verts, List<int> indices,
		Vector3 topLeft, Vector3 topRight, Vector3 outAxis, Vector3 widthAxis,
		float halfWidth, float floorZ, float heightOffset )
	{
		if ( heightOffset > 0f )
		{
			// --- RAISED LEDGE: generate a solid box extending upward ---
			// The ledge lip is a mini-box sitting on top of the deck edge.
			// It has a small outward depth so it reads as a real 3D ledge, not cardboard.
			float lipDepth = 4f; // thickness of the ledge lip in outAxis direction

			// 8 corners of the ledge box
			Vector3 fbl = topLeft;                                                  // front-bottom-left
			Vector3 fbr = topRight;                                                 // front-bottom-right
			Vector3 ftl = topLeft  + Vector3.Up * heightOffset;                      // front-top-left
			Vector3 ftr = topRight + Vector3.Up * heightOffset;                      // front-top-right
			Vector3 bbl = topLeft  - outAxis * lipDepth;                             // back-bottom-left
			Vector3 bbr = topRight - outAxis * lipDepth;                             // back-bottom-right
			Vector3 btl = topLeft  - outAxis * lipDepth + Vector3.Up * heightOffset; // back-top-left
			Vector3 btr = topRight - outAxis * lipDepth + Vector3.Up * heightOffset; // back-top-right

			// Front face (faces +outAxis)
			AddQuad( verts, indices, fbl, fbr, ftl, ftr, outAxis );
			// Top face (faces Up)
			AddQuad( verts, indices, ftl, ftr, btl, btr, Vector3.Up );
			// Back face (faces -outAxis)
			AddQuad( verts, indices, bbr, bbl, btr, btl, -outAxis );
			// Left side (faces -widthAxis)
			AddQuad( verts, indices, bbl, fbl, btl, ftl, -widthAxis );
			// Right side (faces +widthAxis)
			AddQuad( verts, indices, fbr, bbr, ftr, btr, widthAxis );
		}

		// --- Standard drop-down wall from deck edge to floor ---
		Vector3 botLeft  = new Vector3( topLeft.x,  topLeft.y,  floorZ );
		Vector3 botRight = new Vector3( topRight.x, topRight.y, floorZ );

		// Swap bl/br so CCW winding faces outward (+outAxis)
		AddQuad( verts, indices, botLeft, botRight, topLeft, topRight, outAxis );

		// Left skirt (normal = -widthAxis)
		AddQuad( verts, indices,
			botLeft, new Vector3( botLeft.x, botLeft.y, 0f ),
			topLeft, new Vector3( topLeft.x, topLeft.y, 0f ),
			-widthAxis );

		// Right skirt (normal = +widthAxis)
		AddQuad( verts, indices,
			new Vector3( botRight.x, botRight.y, 0f ), botRight,
			new Vector3( topRight.x, topRight.y, 0f ), topRight,
			widthAxis );
	}

	// ========== BANK ==========
	private void BuildBank(
		List<Vertex> verts, List<int> indices,
		Vector3 topLeft, Vector3 topRight, Vector3 outAxis, Vector3 widthAxis,
		float halfWidth, float extension, float deckTop, float floorZ )
	{
		// botLeft/botRight: where the slope meets the ground, 'extension' units out.
		Vector3 botLeft  = topLeft  + outAxis * extension + Vector3.Up * (floorZ - deckTop);
		Vector3 botRight = topRight + outAxis * extension + Vector3.Up * (floorZ - deckTop);

		// REVERTED to original working formula:
		// Cross(across, along) gives an inward-facing normal; * -1 flips it outward.
		Vector3 along  = (botLeft - topLeft).Normal;
		Vector3 across = widthAxis;
		Vector3 normal = Vector3.Cross( across, along ).Normal * -1f;

		// Main slope surface — swap bl/br to flip winding outward
		AddQuad( verts, indices, botRight, botLeft, topRight, topLeft, normal );

		// Side skirts: the sides of the slope are right-triangles.
		// Each triangle: TopCorner (deck edge) → BotCorner (slope foot) → FloorCorner (below TopCorner at Z=0).
		Vector3 floorLeft  = new Vector3( topLeft.x,  topLeft.y,  0f );
		Vector3 floorRight = new Vector3( topRight.x, topRight.y, 0f );

		// Left triangle — normal faces -widthAxis
		AddTriangle( verts, indices, topLeft,  botLeft,  floorLeft,  -widthAxis );
		// Right triangle — normal faces +widthAxis
		AddTriangle( verts, indices, topRight, floorRight, botRight,  widthAxis );
	}

	// ========== KICKER (Quadratic Bezier curve) ==========
	// Bezier control layout:
	//   t=0  → ground level at run-up distance (P0)
	//   t=1  → deck edge top (P2)
	//   P1   → directly below deck edge at floor height — pins top tangent HORIZONTAL
	private void BuildKicker(
		List<Vertex> verts, List<int> indices,
		Vector3 topLeft, Vector3 topRight, Vector3 outAxis, Vector3 widthAxis,
		float halfWidth, float extension, float deckTop, float floorZ )
	{
		Vector3 p0  = topLeft  + outAxis * extension + Vector3.Up * (floorZ - deckTop);
		Vector3 p1  = topLeft  + Vector3.Up * (floorZ - deckTop);
		Vector3 p2  = topLeft;
		Vector3 p0r = topRight + outAxis * extension + Vector3.Up * (floorZ - deckTop);
		Vector3 p1r = topRight + Vector3.Up * (floorZ - deckTop);
		Vector3 p2r = topRight;

		int segs = Math.Max( CurveSegments, 3 );

		// Cache all spine points so we can build per-segment side skirts
		var leftPts  = new Vector3[segs + 1];
		var rightPts = new Vector3[segs + 1];
		for ( int i = 0; i <= segs; i++ )
		{
			float t = (float)i / segs;
			leftPts[i]  = Bezier( p0,  p1,  p2,  t );
			rightPts[i] = Bezier( p0r, p1r, p2r, t );
		}

		for ( int i = 0; i < segs; i++ )
		{
			Vector3 bl = leftPts[i];
			Vector3 br = rightPts[i];
			Vector3 tl = leftPts[i + 1];
			Vector3 tr = rightPts[i + 1];

			// Normal: Cross(widthAxis, tangent) → faces outward from ramp surface
			float   tMid    = ((float)i + 0.5f) / segs;
			Vector3 tangent = BezierTangent( p0, p1, p2, tMid ).Normal;
			Vector3 normal  = Vector3.Cross( widthAxis, tangent ).Normal;

			// Swap bl/br to flip winding so surface faces outward (toward the skater)
			AddQuad( verts, indices, br, bl, tr, tl, normal );

			// Left skirt segment: spine point → floor, normal = -widthAxis
			Vector3 blFloor = new Vector3( bl.x, bl.y, 0f );
			Vector3 tlFloor = new Vector3( tl.x, tl.y, 0f );
			AddQuad( verts, indices,
				bl, blFloor,
				tl, tlFloor,
				-widthAxis );

			// Right skirt segment: spine point → floor, normal = +widthAxis
			Vector3 brFloor = new Vector3( br.x, br.y, 0f );
			Vector3 trFloor = new Vector3( tr.x, tr.y, 0f );
			AddQuad( verts, indices,
				brFloor, br,
				trFloor, tr,
				widthAxis );
		}
	}

	// ========== STAIRS ==========
	// Strict vertex math: steps descend from deck top outward.
	// Side walls follow the stair-step silhouette (L-shaped per step, not a single triangle).
	private void BuildStairs(
		List<Vertex> verts, List<int> indices,
		Vector3 topLeft, Vector3 topRight, Vector3 outAxis, Vector3 widthAxis,
		float halfWidth, float extension, float deckTop, float floorZ )
	{
		int   numSteps = Math.Max( 1, (int)(deckTop / 16f) ); // ~16u per step
		float stepH    = deckTop / numSteps;
		float stepD    = extension / numSteps;

		for ( int i = 0; i < numSteps; i++ )
		{
			// TreadInner: inner edge of this tread (deck-side)
			Vector3 treadInnerL = topLeft  + outAxis * (i * stepD)       - Vector3.Up * (i * stepH);
			Vector3 treadInnerR = topRight + outAxis * (i * stepD)       - Vector3.Up * (i * stepH);

			// TreadOuter: outer edge of this tread (where the riser begins)
			Vector3 treadOuterL = topLeft  + outAxis * ((i + 1) * stepD) - Vector3.Up * (i * stepH);
			Vector3 treadOuterR = topRight + outAxis * ((i + 1) * stepD) - Vector3.Up * (i * stepH);

			// RiserBottom: bottom of the riser
			Vector3 riserBotL   = topLeft  + outAxis * ((i + 1) * stepD) - Vector3.Up * ((i + 1) * stepH);
			Vector3 riserBotR   = topRight + outAxis * ((i + 1) * stepD) - Vector3.Up * ((i + 1) * stepH);

			// --- Tread quad: faces UP (flipped winding) ---
			AddQuad( verts, indices, treadInnerR, treadInnerL, treadOuterR, treadOuterL, Vector3.Up );

			// --- Riser quad: faces outAxis (flipped winding) ---
			AddQuad( verts, indices, riserBotL, riserBotR, treadOuterL, treadOuterR, outAxis );

			// --- Staircase-shaped side walls ---
			// Each step's side profile is an L-shape:
			//   Horizontal part: treadInner → treadOuter (at tread Z)
			//   Vertical part: treadOuter → riserBot (dropping down)
			// We fill from each part of the L down to Z=0.

			// Floor projections
			Vector3 floorInnerL  = new Vector3( treadInnerL.x, treadInnerL.y, 0f );
			Vector3 floorOuterL  = new Vector3( treadOuterL.x, treadOuterL.y, 0f );
			Vector3 floorInnerR  = new Vector3( treadInnerR.x, treadInnerR.y, 0f );
			Vector3 floorOuterR  = new Vector3( treadOuterR.x, treadOuterR.y, 0f );
			Vector3 floorRiserL  = new Vector3( riserBotL.x,   riserBotL.y,   0f );
			Vector3 floorRiserR  = new Vector3( riserBotR.x,   riserBotR.y,   0f );

			// LEFT SIDE (-widthAxis):
			// Quad 1: horizontal tread portion — from treadInner down to floor, across to treadOuter
			AddQuad( verts, indices,
				floorInnerL, floorOuterL,
				treadInnerL, treadOuterL,
				-widthAxis );
			// Quad 2: vertical riser portion — from treadOuter down to riserBot, then to floor
			AddQuad( verts, indices,
				floorOuterL, floorRiserL,
				treadOuterL, riserBotL,
				-widthAxis );

			// RIGHT SIDE (+widthAxis):
			// Quad 1: horizontal tread portion
			AddQuad( verts, indices,
				floorOuterR, floorInnerR,
				treadOuterR, treadInnerR,
				widthAxis );
			// Quad 2: vertical riser portion
			AddQuad( verts, indices,
				floorRiserR, floorOuterR,
				riserBotR,   treadOuterR,
				widthAxis );
		}
	}

	// ==========================================
	// 4. NEIGHBOR / SNAPPING DETECTION
	// ==========================================

	private void DetectAndSnapNeighbors(
		ref FaceType northType, ref FaceType southType,
		ref FaceType eastType,  ref FaceType westType )
	{
		if ( !Scene.IsValid() ) return;

		float hx = DeckSize.x * 0.5f;
		float hy = DeckSize.y * 0.5f;
		float hz = DeckSize.z;
		float probeRadius = 8f; // tolerance in units — half a common grid snap

		// Check each face midpoint for a touching GnarModularBuilder
		if ( IsFaceBlocked( Transform.World.PointToWorld( new Vector3( hx, 0, hz * 0.5f ) ), probeRadius ) )
			northType = FaceType.None;

		if ( IsFaceBlocked( Transform.World.PointToWorld( new Vector3( -hx, 0, hz * 0.5f ) ), probeRadius ) )
			southType = FaceType.None;

		if ( IsFaceBlocked( Transform.World.PointToWorld( new Vector3( 0, hy, hz * 0.5f ) ), probeRadius ) )
			eastType = FaceType.None;

		if ( IsFaceBlocked( Transform.World.PointToWorld( new Vector3( 0, -hy, hz * 0.5f ) ), probeRadius ) )
			westType = FaceType.None;
	}

	/// <summary>
	/// Returns true if there is another GnarModularBuilder overlapping a sphere
	/// at 'worldPos' (excluding this object).
	/// </summary>
	private bool IsFaceBlocked( Vector3 worldPos, float radius )
	{
		foreach ( var other in Scene.GetAllComponents<GnarModularBuilder>() )
		{
			if ( other == this ) continue;

			// Use the other piece's bounding box in world space to do a quick check
			var otherBounds = other.GameObject.GetBounds();
			if ( otherBounds.Contains( worldPos ) ||
			     otherBounds.Overlaps( new BBox( worldPos - radius, worldPos + radius ) ) )
			{
				return true;
			}
		}
		return false;
	}

	// ==========================================
	// 5. MATH HELPERS
	// ==========================================

	/// <summary>
	/// Evaluates a Quadratic Bezier at parameter t.
	/// P0 = start, P1 = control, P2 = end.
	/// </summary>
	private static Vector3 Bezier( Vector3 p0, Vector3 p1, Vector3 p2, float t )
	{
		float u = 1f - t;
		return (u * u * p0) + (2f * u * t * p1) + (t * t * p2);
	}

	/// <summary>
	/// First derivative of the Quadratic Bezier (tangent direction at t).
	/// </summary>
	private static Vector3 BezierTangent( Vector3 p0, Vector3 p1, Vector3 p2, float t )
	{
		return 2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1);
	}

	/// <summary>
	/// Adds a single triangle. Uses the same (0,2,1) index swap as AddQuad so the
	/// visible face matches the supplied normal. Pass vertices in the order that
	/// Cross(v2-v0, v1-v0) equals the desired normal.
	/// </summary>
	private static void AddTriangle(
		List<Vertex> verts, List<int> indices,
		Vector3 v0, Vector3 v1, Vector3 v2,
		Vector3 normal )
	{
		int start = verts.Count;
		verts.Add( new Vertex( v0, normal, Vector3.Right, new Vector2( v0.y / 64f, (v0.z + v0.x) / 64f ) ) );
		verts.Add( new Vertex( v1, normal, Vector3.Right, new Vector2( v1.y / 64f, (v1.z + v1.x) / 64f ) ) );
		verts.Add( new Vertex( v2, normal, Vector3.Right, new Vector2( v2.y / 64f, (v2.z + v2.x) / 64f ) ) );
		// Same winding swap as AddQuad: renders as (v0, v2, v1)
		indices.Add( start + 0 );
		indices.Add( start + 2 );
		indices.Add( start + 1 );
	}

	/// <summary>
	/// Adds a quad (two triangles) to the provided vertex/index lists.
	/// Winding order matches QpBuilder convention (CCW from outside).
	/// </summary>
	private static void AddQuad(
		List<Vertex> verts, List<int> indices,
		Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr,
		Vector3 normal )
	{
		int start = verts.Count;

		// World-space UVs — same scale as QpBuilder to keep texture density consistent
		Vector2 uv_bl = new Vector2( bl.y / 64f, (bl.z + bl.x) / 64f );
		Vector2 uv_br = new Vector2( br.y / 64f, (br.z + br.x) / 64f );
		Vector2 uv_tl = new Vector2( tl.y / 64f, (tl.z + tl.x) / 64f );
		Vector2 uv_tr = new Vector2( tr.y / 64f, (tr.z + tr.x) / 64f );

		verts.Add( new Vertex( bl, normal, Vector3.Right, uv_bl ) );
		verts.Add( new Vertex( br, normal, Vector3.Right, uv_br ) );
		verts.Add( new Vertex( tl, normal, Vector3.Right, uv_tl ) );
		verts.Add( new Vertex( tr, normal, Vector3.Right, uv_tr ) );

		// CCW winding (same as QpBuilder)
		indices.Add( start + 0 );
		indices.Add( start + 2 );
		indices.Add( start + 1 );

		indices.Add( start + 1 );
		indices.Add( start + 2 );
		indices.Add( start + 3 );
	}

	// ==========================================
	// 6. EDITOR GIZMOS
	// ==========================================

	protected override void DrawGizmos()
	{
		float hx = DeckSize.x * 0.5f;
		float hy = DeckSize.y * 0.5f;
		float hz = DeckSize.z;

		Gizmo.Draw.Color = Color.Cyan.WithAlpha( 0.5f );
		Gizmo.Draw.LineThickness = 2f;

		// Deck outline
		Gizmo.Draw.Line( new Vector3( -hx, -hy, hz ), new Vector3( hx, -hy, hz ) );
		Gizmo.Draw.Line( new Vector3( hx, -hy, hz ),  new Vector3( hx,  hy, hz ) );
		Gizmo.Draw.Line( new Vector3( hx,  hy, hz ),  new Vector3( -hx,  hy, hz ) );
		Gizmo.Draw.Line( new Vector3( -hx,  hy, hz ), new Vector3( -hx, -hy, hz ) );

		// Face direction labels
		DrawFaceArrow( new Vector3( hx, 0, hz ), Vector3.Forward,  "N " + North );
		DrawFaceArrow( new Vector3( -hx, 0, hz ), Vector3.Backward, "S " + South );
		DrawFaceArrow( new Vector3( 0, hy, hz ),  Vector3.Right,    "E " + East );
		DrawFaceArrow( new Vector3( 0, -hy, hz ), Vector3.Left,     "W " + West );
	}

	private void DrawFaceArrow( Vector3 origin, Vector3 dir, string label )
	{
		Gizmo.Draw.Color = Color.Yellow;
		Gizmo.Draw.Arrow( origin, origin + dir * 20f, 6f, 2f );
		Gizmo.Draw.Color = Color.White;
		Gizmo.Draw.ScreenText( label, Gizmo.Camera.ToScreen( Transform.World.PointToWorld( origin + dir * 25f ) ), size: 14 );
	}
}

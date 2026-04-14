using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

[Title( "Gnar QP Builder" ), Category( "Gnar Tools" )]
public sealed class QpBuilder : Component, Component.ExecuteInEditor
{
	[Property, Group("Dimensions"), Range( 32f, 512f )] 
	public float Radius { get; set; } = 150f;
	
	[Property, Group("Dimensions"), Range( 64f, 1024f )] 
	public float Width { get; set; } = 256f;

	[Property, Group("Dimensions"), Range( 0f, 512f )] 
	public float DeckDepth { get; set; } = 64f;
	
	[Property, Group("Dimensions"), Range( 5, 30 )] 
	public int Segments { get; set; } = 15;

	[Property, Group("Physics & Tags"), Range( 10f, 85f )] 
	public float VertThresholdAngle { get; set; } = 45f;

	[Property, Group("Materials")] 
	public Material GroundMaterial { get; set; }
	
	[Property, Group("Materials")] 
	public Material VertMaterial { get; set; }

	[Property, Group("Materials")] 
	public Material WallMaterial { get; set; }

	[Property, Group("Lip Rail")]
	public bool ShowLipRail { get; set; } = true;

	[Property, Group("Lip Rail"), Range( 1f, 8f )]
	public float LipRailRadius { get; set; } = 2.5f;

	[Property, Group("Lip Rail")]
	public Material LipRailMaterial { get; set; }

	private bool _building = false;

	protected override void OnValidate()
	{
		if ( !Active || _building ) return;
		BuildRamp();
	}

	protected override void OnStart()
	{
		BuildRamp();
	}

	[Button("Rebuild Ramp")]
	public void BuildRamp()
	{
		if ( !GameObject.IsValid() || !Active || _building ) return;
		_building = true;

		var matGround = GroundMaterial ?? Material.Load( "textures/skate_objs/mat_qp_ground.vmat" );
		var matVert   = VertMaterial   ?? Material.Load( "textures/skate_objs/mat_qp_vert.vmat" );
		var matWall   = WallMaterial   ?? Material.Load( "textures/skate_objs/mat_wall.vmat" );

		if ( matGround == null || matVert == null || matWall == null )
		{
			Log.Warning( "[QpBuilder] Could not load default materials — check textures/skate_objs/." );
			return;
		}

		// Visual stays on parent. Collision splits across 4 tagged child GameObjects.
		Components.Get<ModelCollider>()?.Destroy();

		var renderer      = Components.GetOrCreate<ModelRenderer>();
		var visualBuilder = new ModelBuilder();

		var groundVerts   = new List<Vertex>();  // lower transition  → tag: skateable
		var vertVerts     = new List<Vertex>();  // upper transition  → tag: vert
		var deckVerts     = new List<Vertex>();  // flat deck top     → tag: skateable
		var wallVerts     = new List<Vertex>();  // all sides + back  → tag: wall

		var groundIndices = new List<int>();
		var vertIndices   = new List<int>();
		var deckIndices   = new List<int>();
		var wallIndices   = new List<int>();

		float halfWidth = Width / 2f;

		// 1. GENERATE THE RAMP TRANSITION
		for ( int i = 0; i < Segments; i++ )
		{
			float t1 = (float)i / Segments;
			float t2 = (float)(i + 1) / Segments;

			float angle1 = t1 * (MathF.PI / 2f);
			float angle2 = t2 * (MathF.PI / 2f);

			float x1 = MathF.Sin( angle1 ) * Radius;
			float z1 = Radius - (MathF.Cos( angle1 ) * Radius);

			float x2 = MathF.Sin( angle2 ) * Radius;
			float z2 = Radius - (MathF.Cos( angle2 ) * Radius);

			float angleMid      = ((t1 + t2) / 2f) * (MathF.PI / 2f);
			float slopeAngleDeg = angleMid * (180f / MathF.PI);
			bool  isVert        = slopeAngleDeg > VertThresholdAngle;

			var targetVerts   = isVert ? vertVerts   : groundVerts;
			var targetIndices = isVert ? vertIndices  : groundIndices;

			Vector3 normal = new Vector3( -MathF.Sin(angleMid), 0, MathF.Cos(angleMid) ).Normal;

			Vector3 bl = new Vector3( x1, -halfWidth, z1 );
			Vector3 br = new Vector3( x1,  halfWidth, z1 );
			Vector3 tl = new Vector3( x2, -halfWidth, z2 );
			Vector3 tr = new Vector3( x2,  halfWidth, z2 );

			AddQuad( targetVerts, targetIndices, bl, br, tl, tr, normal );

			// Side walls for this segment
			AddQuad( wallVerts, wallIndices,
				new Vector3(x1, halfWidth, 0),  new Vector3(x2, halfWidth, 0),
				new Vector3(x1, halfWidth, z1), new Vector3(x2, halfWidth, z2),
				new Vector3(0, 1, 0) );

			AddQuad( wallVerts, wallIndices,
				new Vector3(x2, -halfWidth, 0),  new Vector3(x1, -halfWidth, 0),
				new Vector3(x2, -halfWidth, z2), new Vector3(x1, -halfWidth, z1),
				new Vector3(0, -1, 0) );
		}

		// 2. DECK & BACK WALL
		if ( DeckDepth > 0 )
		{
			// Deck top → its own "skateable" child collider
			AddQuad( deckVerts, deckIndices,
				new Vector3(Radius, -halfWidth, Radius), new Vector3(Radius, halfWidth, Radius),
				new Vector3(Radius + DeckDepth, -halfWidth, Radius), new Vector3(Radius + DeckDepth, halfWidth, Radius),
				new Vector3(0, 0, 1) );

			// Back + deck side walls → wall child collider
			AddQuad( wallVerts, wallIndices,
				new Vector3(Radius + DeckDepth,  halfWidth, 0), new Vector3(Radius + DeckDepth, -halfWidth, 0),
				new Vector3(Radius + DeckDepth,  halfWidth, Radius), new Vector3(Radius + DeckDepth, -halfWidth, Radius),
				new Vector3(1, 0, 0) );

			AddQuad( wallVerts, wallIndices,
				new Vector3(Radius, halfWidth, 0), new Vector3(Radius + DeckDepth, halfWidth, 0),
				new Vector3(Radius, halfWidth, Radius), new Vector3(Radius + DeckDepth, halfWidth, Radius),
				new Vector3(0, 1, 0) );

			AddQuad( wallVerts, wallIndices,
				new Vector3(Radius + DeckDepth, -halfWidth, 0), new Vector3(Radius, -halfWidth, 0),
				new Vector3(Radius + DeckDepth, -halfWidth, Radius), new Vector3(Radius, -halfWidth, Radius),
				new Vector3(0, -1, 0) );
		}

		// 3. BOUNDING BOX
		BBox bounds = new BBox( new Vector3( 0, -halfWidth, 0 ), new Vector3( Radius + DeckDepth, halfWidth, Radius ) );

		// 4. BAKE VISUAL MESHES (parent renderer only — no collision here)
		if ( groundIndices.Count > 0 )
		{
			var groundMesh = new Mesh( matGround );
			groundMesh.CreateVertexBuffer( groundVerts.Count, Vertex.Layout, groundVerts.ToArray() );
			groundMesh.CreateIndexBuffer( groundIndices.Count, groundIndices );
			groundMesh.Bounds = bounds;
			visualBuilder.AddMesh( groundMesh );
		}

		if ( vertIndices.Count > 0 )
		{
			var vertMesh = new Mesh( matVert );
			vertMesh.CreateVertexBuffer( vertVerts.Count, Vertex.Layout, vertVerts.ToArray() );
			vertMesh.CreateIndexBuffer( vertIndices.Count, vertIndices );
			vertMesh.Bounds = bounds;
			visualBuilder.AddMesh( vertMesh );
		}

		if ( deckIndices.Count > 0 )
		{
			var deckMesh = new Mesh( matGround );  // deck shares the ground material visually
			deckMesh.CreateVertexBuffer( deckVerts.Count, Vertex.Layout, deckVerts.ToArray() );
			deckMesh.CreateIndexBuffer( deckIndices.Count, deckIndices );
			deckMesh.Bounds = bounds;
			visualBuilder.AddMesh( deckMesh );
		}

		if ( wallIndices.Count > 0 )
		{
			var wallMesh = new Mesh( matWall );
			wallMesh.CreateVertexBuffer( wallVerts.Count, Vertex.Layout, wallVerts.ToArray() );
			wallMesh.CreateIndexBuffer( wallIndices.Count, wallIndices );
			wallMesh.Bounds = bounds;
			visualBuilder.AddMesh( wallMesh );
		}

		renderer.Model = visualBuilder.Create();

		// 5. CHILD COLLIDERS — one per surface type, each with its own tag
		BuildChildCollider( "Collider_Ground", "skateable", groundVerts, groundIndices );
		BuildChildCollider( "Collider_Vert",   "vert",      vertVerts,   vertIndices   );
		BuildChildCollider( "Collider_Deck",   "skateable", deckVerts,   deckIndices   );
		BuildChildCollider( "Collider_Wall",   "wall",      wallVerts,   wallIndices   );

		// Lip rail
		BuildLipRail();
		_building = false;
	}

	private void BuildLipRail()
	{
		var existing = GameObject.Children.FirstOrDefault( c => c.Name == "LipRail" );
		existing?.Destroy();

		// Always create the rail so the grind spline (RailStart/RailEnd) is always present.
		// Visibility is controlled separately via the ModelRenderer.
		var lipPos = new Vector3( Radius - (LipRailRadius * 0.5f), 0f, Radius + (LipRailRadius * 0.5f) );

		var child = new GameObject( true, "LipRail" );
		child.SetParent( GameObject, false );
		child.LocalPosition = lipPos;
		child.LocalRotation = Rotation.FromYaw( 90f ); // Forward → parent's Y axis

		var rail = child.Components.Create<ProceduralRail>();
		rail.BuildCollision = false;
		rail.Length       = Width;
		rail.Height       = 0f;
		rail.Radius       = LipRailRadius;
		rail.Sides        = 8;
		rail.RailMaterial = LipRailMaterial;
		rail.BuildMesh();

		// Hide the mesh if ShowLipRail is off — the spline endpoints remain active for grinding.
		var renderer = child.Components.Get<ModelRenderer>();
		if ( renderer != null ) renderer.Enabled = ShowLipRail;
	}

	private void BuildChildCollider( string childName, string tag, List<Vertex> verts, List<int> indices )
	{
		var existing = GameObject.Children.FirstOrDefault( c => c.Name == childName );
		existing?.Destroy();

		if ( indices.Count == 0 ) return;

		var child = new GameObject( true, childName );
		child.SetParent( GameObject, false );
		child.Tags.Add( tag );

		var mb = new ModelBuilder();
		mb.AddCollisionMesh( verts.Select( v => v.Position ).ToArray(), indices.ToArray() );

		var col   = child.Components.Create<ModelCollider>();
		col.Model = mb.Create();
	}

	private void AddQuad( List<Vertex> verts, List<int> indices, Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr, Vector3 normal )
	{
		int start = verts.Count;

		Vector2 uv_bl = new Vector2(bl.y / 64f, (bl.z + bl.x) / 64f);
		Vector2 uv_br = new Vector2(br.y / 64f, (br.z + br.x) / 64f);
		Vector2 uv_tl = new Vector2(tl.y / 64f, (tl.z + tl.x) / 64f);
		Vector2 uv_tr = new Vector2(tr.y / 64f, (tr.z + tr.x) / 64f);

		verts.Add( new Vertex( bl, normal, Vector3.Right, uv_bl ) );
		verts.Add( new Vertex( br, normal, Vector3.Right, uv_br ) );
		verts.Add( new Vertex( tl, normal, Vector3.Right, uv_tl ) );
		verts.Add( new Vertex( tr, normal, Vector3.Right, uv_tr ) );

		indices.Add( start + 0 );
		indices.Add( start + 2 );
		indices.Add( start + 1 );

		indices.Add( start + 1 );
		indices.Add( start + 2 );
		indices.Add( start + 3 );
	}
}
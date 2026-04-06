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

	protected override void OnValidate()
	{
		if ( !Active ) return; 
		BuildRamp();
	}

	protected override void OnStart()
	{
		BuildRamp();
	}

	[Button("Rebuild Ramp")]
	public void BuildRamp()
	{
		if ( !GameObject.IsValid() || !Active ) return; 

		var matGround = GroundMaterial ?? Material.Load( "materials/default.vmat" );
		var matVert = VertMaterial ?? Material.Load( "materials/default.vmat" );

		var renderer = Components.GetOrCreate<ModelRenderer>();
		var collider = Components.GetOrCreate<ModelCollider>();
		var modelBuilder = new ModelBuilder();
		
		var groundVerts = new List<Vertex>();
		var vertVerts = new List<Vertex>();
		var groundIndices = new List<int>();
		var vertIndices = new List<int>();

		float halfWidth = Width / 2f;

		// 1. GENERATE THE RAMP TRANSITION
		for ( int i = 0; i < Segments; i++ )
		{
			float t1 = (float)i / Segments;
			float t2 = (float)(i + 1) / Segments;

			// Fixed Math: Starts flat at origin, curves up to Radius
			float angle1 = t1 * (MathF.PI / 2f);
			float angle2 = t2 * (MathF.PI / 2f);

			float x1 = MathF.Sin( angle1 ) * Radius;
			float z1 = Radius - (MathF.Cos( angle1 ) * Radius);

			float x2 = MathF.Sin( angle2 ) * Radius;
			float z2 = Radius - (MathF.Cos( angle2 ) * Radius);

			// Slope calculation (0 degrees = flat floor, 90 degrees = vertical wall)
			float angleMid = ((t1 + t2) / 2f) * (MathF.PI / 2f);
			float slopeAngleDeg = angleMid * (180f / MathF.PI);
			bool isVert = slopeAngleDeg > VertThresholdAngle;

			var targetVerts = isVert ? vertVerts : groundVerts;
			var targetIndices = isVert ? vertIndices : groundIndices;

			// Normal points OUT from the ramp towards the skater
			Vector3 normal = new Vector3( -MathF.Sin(angleMid), 0, MathF.Cos(angleMid) ).Normal;

			// Points for the face
			Vector3 bl = new Vector3( x1, -halfWidth, z1 );
			Vector3 br = new Vector3( x1, halfWidth, z1 );
			Vector3 tl = new Vector3( x2, -halfWidth, z2 );
			Vector3 tr = new Vector3( x2, halfWidth, z2 );

			AddQuad( targetVerts, targetIndices, bl, br, tl, tr, normal );

			// Build Side Walls for this segment (Added to Ground mesh)
			// Left side
			AddQuad( groundVerts, groundIndices, 
				new Vector3(x1, halfWidth, 0), new Vector3(x2, halfWidth, 0), 
				new Vector3(x1, halfWidth, z1), new Vector3(x2, halfWidth, z2), 
				new Vector3(0, 1, 0) );
			
			// Right side
			AddQuad( groundVerts, groundIndices, 
				new Vector3(x2, -halfWidth, 0), new Vector3(x1, -halfWidth, 0), 
				new Vector3(x2, -halfWidth, z2), new Vector3(x1, -halfWidth, z1), 
				new Vector3(0, -1, 0) );
		}

		// 2. GENERATE THE DECK & BACK WALL
		if ( DeckDepth > 0 )
		{
			// Deck top
			AddQuad( groundVerts, groundIndices, 
				new Vector3(Radius, -halfWidth, Radius), new Vector3(Radius, halfWidth, Radius), 
				new Vector3(Radius + DeckDepth, -halfWidth, Radius), new Vector3(Radius + DeckDepth, halfWidth, Radius), 
				new Vector3(0, 0, 1) );

			// Back wall
			AddQuad( groundVerts, groundIndices, 
				new Vector3(Radius + DeckDepth, halfWidth, 0), new Vector3(Radius + DeckDepth, -halfWidth, 0), 
				new Vector3(Radius + DeckDepth, halfWidth, Radius), new Vector3(Radius + DeckDepth, -halfWidth, Radius), 
				new Vector3(1, 0, 0) );

			// Deck side walls
			AddQuad( groundVerts, groundIndices, 
				new Vector3(Radius, halfWidth, 0), new Vector3(Radius + DeckDepth, halfWidth, 0), 
				new Vector3(Radius, halfWidth, Radius), new Vector3(Radius + DeckDepth, halfWidth, Radius), 
				new Vector3(0, 1, 0) );

			AddQuad( groundVerts, groundIndices, 
				new Vector3(Radius + DeckDepth, -halfWidth, 0), new Vector3(Radius, -halfWidth, 0), 
				new Vector3(Radius + DeckDepth, -halfWidth, Radius), new Vector3(Radius, -halfWidth, Radius), 
				new Vector3(0, -1, 0) );
		}

		// 3. BOUNDING BOX (Crucial so it doesn't turn invisible)
		BBox bounds = new BBox( new Vector3( 0, -halfWidth, 0 ), new Vector3( Radius + DeckDepth, halfWidth, Radius ) );

		// 4. BAKE MESHES
		if ( groundIndices.Count > 0 )
		{
			var groundMesh = new Mesh( matGround );
			groundMesh.CreateVertexBuffer( groundVerts.Count, Vertex.Layout, groundVerts );
			groundMesh.CreateIndexBuffer( groundIndices.Count, groundIndices );
			groundMesh.Bounds = bounds;
			modelBuilder.AddMesh( groundMesh );
		}

		if ( vertIndices.Count > 0 )
		{
			var vertMesh = new Mesh( matVert );
			vertMesh.CreateVertexBuffer( vertVerts.Count, Vertex.Layout, vertVerts );
			vertMesh.CreateIndexBuffer( vertIndices.Count, vertIndices );
			vertMesh.Bounds = bounds;
			modelBuilder.AddMesh( vertMesh );
		}

		// THE COLLISION FIX: We must tell the ModelBuilder which parts are solid!
		modelBuilder.AddCollisionMesh( groundVerts.Select( v => v.Position ).ToArray(), groundIndices.ToArray() );
		modelBuilder.AddCollisionMesh( vertVerts.Select( v => v.Position ).ToArray(), vertIndices.ToArray() );

		var finalModel = modelBuilder.Create();
		
		// Apply to the scene
		renderer.Model = finalModel;
		collider.Model = finalModel;
	}

// Helper to easily draw squares/rectangles without messing up the Triangle Math
	private void AddQuad( List<Vertex> verts, List<int> indices, Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr, Vector3 normal )
	{
		int start = verts.Count;
		
		// World-space UVs to prevent extreme stretching on the textures
		Vector2 uv_bl = new Vector2(bl.y / 64f, (bl.z + bl.x) / 64f);
		Vector2 uv_br = new Vector2(br.y / 64f, (br.z + br.x) / 64f);
		Vector2 uv_tl = new Vector2(tl.y / 64f, (tl.z + tl.x) / 64f);
		Vector2 uv_tr = new Vector2(tr.y / 64f, (tr.z + tr.x) / 64f);

		verts.Add( new Vertex( bl, normal, Vector3.Right, uv_bl ) );
		verts.Add( new Vertex( br, normal, Vector3.Right, uv_br ) );
		verts.Add( new Vertex( tl, normal, Vector3.Right, uv_tl ) );
		verts.Add( new Vertex( tr, normal, Vector3.Right, uv_tr ) );

		// THE FIX: We swapped the order here to reverse the "Winding Order"
		indices.Add( start + 0 );
		indices.Add( start + 2 ); // Swapped with 1
		indices.Add( start + 1 ); // Swapped with 2

		indices.Add( start + 1 ); // Swapped with 2
		indices.Add( start + 2 ); // Swapped with 1
		indices.Add( start + 3 );
	}
}
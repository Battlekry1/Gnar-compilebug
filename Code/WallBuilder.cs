using Sandbox;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Invisible (or visible) wall volume for wallrides and wallplants.
/// Fits over any prefab geometry — use transform to position, rotate, and scale.
/// The collision child is always tagged "wall" so SkaterController can detect it.
/// </summary>
[Title( "Gnar Wall Builder" ), Category( "Gnar Tools" )]
public sealed class WallBuilder : Component, Component.ExecuteInEditor
{
	// ── Dimensions ───────────────────────────────────────────────────────────

	[Property, Group( "Dimensions" ), Range( 16f, 2048f ),
	 Description( "Width of the wall along the local Y axis" )]
	public float Width { get; set; } = 256f;

	[Property, Group( "Dimensions" ), Range( 16f, 1024f ),
	 Description( "Height of the wall along the local Z axis" )]
	public float Height { get; set; } = 128f;

	[Property, Group( "Dimensions" ), Range( 1f, 64f ),
	 Description( "Collision depth along local X — keep thin (4-8) when overlaying existing geometry" )]
	public float Thickness { get; set; } = 8f;

	// ── Visual ───────────────────────────────────────────────────────────────

	[Property, Group( "Visual" ),
	 Description( "Show a visible mesh — disable for invisible collision only" )]
	public bool ShowVisual { get; set; } = false;

	[Property, Group( "Visual" )]
	public Material WallMaterial { get; set; }

	// ── Internal ─────────────────────────────────────────────────────────────

	private bool _building = false;

	protected override void OnValidate()
	{
		if ( !Active || _building ) return;
		Build();
	}

	protected override void OnStart()
	{
		Build();
	}

	[Button( "Rebuild Wall" )]
	public void Build()
	{
		if ( !GameObject.IsValid() || !Active || _building ) return;
		_building = true;

		float hw = Width     / 2f;
		float ht = Thickness / 2f;

		var verts   = new List<Vertex>();
		var indices = new List<int>();

		var bounds = new BBox( new Vector3( -ht, -hw, 0 ), new Vector3( ht, hw, Height ) );

		// Front face  (normal –X)
		AddQuad( verts, indices,
			new Vector3( -ht, -hw, 0      ), new Vector3( -ht,  hw, 0      ),
			new Vector3( -ht, -hw, Height ), new Vector3( -ht,  hw, Height ),
			new Vector3( -1, 0, 0 ) );

		// Back face  (normal +X)
		AddQuad( verts, indices,
			new Vector3(  ht,  hw, 0      ), new Vector3(  ht, -hw, 0      ),
			new Vector3(  ht,  hw, Height ), new Vector3(  ht, -hw, Height ),
			new Vector3(  1, 0, 0 ) );

		// Top cap  (+Z)
		AddQuad( verts, indices,
			new Vector3( -ht, -hw, Height ), new Vector3(  ht, -hw, Height ),
			new Vector3( -ht,  hw, Height ), new Vector3(  ht,  hw, Height ),
			new Vector3( 0, 0, 1 ) );

		// Left cap  (–Y)
		AddQuad( verts, indices,
			new Vector3(  ht, -hw, 0      ), new Vector3( -ht, -hw, 0      ),
			new Vector3(  ht, -hw, Height ), new Vector3( -ht, -hw, Height ),
			new Vector3( 0, -1, 0 ) );

		// Right cap  (+Y)
		AddQuad( verts, indices,
			new Vector3( -ht,  hw, 0      ), new Vector3(  ht,  hw, 0      ),
			new Vector3( -ht,  hw, Height ), new Vector3(  ht,  hw, Height ),
			new Vector3( 0,  1, 0 ) );

		// ── Visual on parent renderer ─────────────────────────────────────────
		var renderer = Components.GetOrCreate<ModelRenderer>();
		if ( ShowVisual && indices.Count > 0 )
		{
			var mat  = WallMaterial ?? Material.Load( "materials/default.vmat" );
			var vmb  = new ModelBuilder();
			var mesh = new Mesh( mat );
			mesh.CreateVertexBuffer( verts.Count, Vertex.Layout, verts.ToArray() );
			mesh.CreateIndexBuffer( indices.Count, indices );
			mesh.Bounds = bounds;
			vmb.AddMesh( mesh );
			renderer.Model   = vmb.Create();
			renderer.Enabled = true;
		}
		else
		{
			renderer.Enabled = false;
		}

		// ── Collision child — always present, always tagged "wall" ────────────
		var existing = GameObject.Children.FirstOrDefault( c => c.Name == "Collider_Wall" );
		existing?.Destroy();

		var child = new GameObject( true, "Collider_Wall" );
		child.SetParent( GameObject, false );
		child.Tags.Add( "wall" );

		var cmb      = new ModelBuilder();
		var positions = verts.Select( v => v.Position ).ToArray();
		cmb.AddCollisionMesh( positions, indices.ToArray() );

		var collider = child.Components.Create<ModelCollider>();
		collider.Model = cmb.Create();

		_building = false;
	}

	// ── Gizmo ─────────────────────────────────────────────────────────────────

	protected override void DrawGizmos()
	{
		float hw = Width     / 2f;
		float ht = Thickness / 2f;

		var bounds = new BBox( new Vector3( -ht, -hw, 0 ), new Vector3( ht, hw, Height ) );

		// Make the volume clickable / selectable in the viewport
		Gizmo.Hitbox.BBox( bounds );

		// Tinted fill when selected
		if ( Gizmo.IsSelected )
		{
			Gizmo.Draw.Color = Color.White.WithAlpha( 0.08f );
			Gizmo.Draw.SolidBox( bounds );
		}

		// Outline — cyan when invisible, white when visual mesh is on
		Gizmo.Draw.Color       = ShowVisual ? Color.White.WithAlpha( 0.6f ) : new Color( 0.2f, 0.85f, 1f, 0.9f );
		Gizmo.Draw.LineThickness = Gizmo.IsSelected ? 2f : 1f;
		Gizmo.Draw.LineBBox( bounds );

		// Normal arrow on the front face so it is obvious which way –X is pointing
		Gizmo.Draw.Color       = new Color( 1f, 0.4f, 0.2f, 0.9f );
		Gizmo.Draw.LineThickness = 2f;
		var faceCentre = new Vector3( -ht - 2f, 0f, Height * 0.5f );
		Gizmo.Draw.Arrow( faceCentre, faceCentre + new Vector3( -32f, 0f, 0f ), 8f, 2f );
	}

	// ── Shared quad helper (matches QpBuilder convention) ────────────────────

	private static void AddQuad( List<Vertex> verts, List<int> indices,
	                              Vector3 bl, Vector3 br, Vector3 tl, Vector3 tr,
	                              Vector3 normal )
	{
		int start = verts.Count;

		Vector2 uv_bl = new Vector2( bl.y / 64f, bl.z / 64f );
		Vector2 uv_br = new Vector2( br.y / 64f, br.z / 64f );
		Vector2 uv_tl = new Vector2( tl.y / 64f, tl.z / 64f );
		Vector2 uv_tr = new Vector2( tr.y / 64f, tr.z / 64f );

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

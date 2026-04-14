using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;

[Title( "Gnar Procedural Rail" ), Category( "Gnar Tools" )]
public partial class ProceduralRail : Component, Component.ExecuteInEditor
{
    [Property, Group("Dimensions"), Description("Length of the rail")] 
    public float Length { get; set; } = 200f;
    
    [Property, Group("Dimensions"), Description("Height of the rail off the ground")] 
    public float Height { get; set; } = 30f;

    [Property, Group("Dimensions"), Description("Radius of the metal pipe")]
    public float Radius { get; set; } = 2.5f; 

    [Property, Group("Dimensions"), Description("How many sides the pipe has (8 is standard THPS style)")]
    public int Sides { get; set; } = 8;

    // NO MORE CYLINDER MODEL REQUIRED! We just need a material slot.
    [Property, Group("Materials")]
    public Material RailMaterial { get; set; }

    [Property, Group("Physics"), Description("When false the rail is visual-only — no collision mesh is baked. Use for lip rails on QPs.")]
    public bool BuildCollision { get; set; } = true;

    // The mathematical endpoints for the Grind Magnet (World Space)
    public Vector3 RailStart => Transform.Position - (Transform.Rotation.Forward * (Length * 0.5f)) + (Transform.Rotation.Up * Height);
    public Vector3 RailEnd => Transform.Position + (Transform.Rotation.Forward * (Length * 0.5f)) + (Transform.Rotation.Up * Height);

    protected override void OnValidate()
    {
        if ( !Active ) return;
        BuildMesh();
    }

    protected override void OnStart()
    {
        BuildMesh();
    }

    [Button( "Build Rail Mesh" )]
    public void BuildMesh()
    {
        if ( !GameObject.IsValid() || !Active ) return;

        // Clean up any old child objects from the previous version of the script
        foreach ( var child in GameObject.Children.ToArray() )
        {
            if ( child.Name.StartsWith("Visual_") ) child.Destroy();
        }

        var matRail = RailMaterial ?? Material.Load( "materials/default.vmat" );
        var renderer = Components.GetOrCreate<ModelRenderer>();

        // Remove any existing collider if collision is disabled
        if ( !BuildCollision )
            Components.Get<ModelCollider>()?.Destroy();

        var collider = BuildCollision ? Components.GetOrCreate<ModelCollider>() : null;
        var modelBuilder = new ModelBuilder();

        var verts = new List<Vertex>();
        var indices = new List<int>();

        // --- LOCAL SPACE POSITIONS FOR MESH GENERATION ---
        Vector3 topPipeStart = new Vector3( -Length * 0.5f, 0, Height );
        Vector3 topPipeEnd = new Vector3( Length * 0.5f, 0, Height );

        float legOffset = (Length * 0.5f) - Radius - 5f; // Inset the legs slightly
        Vector3 leftLegStart = new Vector3( -legOffset, 0, 0 );
        Vector3 leftLegEnd = new Vector3( -legOffset, 0, Height );
        
        Vector3 rightLegStart = new Vector3( legOffset, 0, 0 );
        Vector3 rightLegEnd = new Vector3( legOffset, 0, Height );

        // 1. GENERATE MAIN HORIZONTAL PIPE
        AddCylinder( verts, indices, topPipeStart, topPipeEnd, Radius, Sides );

        // 2. GENERATE SUPPORT LEGS
        AddCylinder( verts, indices, leftLegStart, leftLegEnd, Radius, Sides );
        AddCylinder( verts, indices, rightLegStart, rightLegEnd, Radius, Sides );

        // 3. BAKE THE MESH
        if ( indices.Count > 0 )
        {
            var railMesh = new Mesh( matRail );
            railMesh.CreateVertexBuffer( verts.Count, Vertex.Layout, verts );
            railMesh.CreateIndexBuffer( indices.Count, indices );
            
            // Set bounds so the engine knows when to render it
            railMesh.Bounds = new BBox( new Vector3( -Length * 0.5f, -Radius, 0 ), new Vector3( Length * 0.5f, Radius, Height + Radius ) );
            modelBuilder.AddMesh( railMesh );
        }

        // 4. GENERATE COLLISION (optional — disabled for visual-only rails like coping)
        var finalModel = modelBuilder.Create();
        renderer.Model = finalModel;

        if ( BuildCollision )
        {
            modelBuilder.AddCollisionMesh( verts.Select( v => v.Position ).ToArray(), indices.ToArray() );
            collider.Model = modelBuilder.Create();
        }
        else
        {
            Components.Get<ModelCollider>()?.Destroy();
        }
    }

    // --- HELPER FUNCTION: THE PROCEDURAL TUBE BUILDER ---
    private void AddCylinder( List<Vertex> verts, List<int> indices, Vector3 start, Vector3 end, float radius, int sides )
    {
        Vector3 dir = (end - start).Normal;
        float length = (end - start).Length;
        
        // Find orthogonal axes to draw the circular profile
        Vector3 upAxis = Vector3.Up;
        if ( MathF.Abs( Vector3.Dot( dir, upAxis ) ) > 0.99f ) 
            upAxis = Vector3.Forward; // Prevent Gimbal Lock on vertical legs
            
        Vector3 rightAxis = Vector3.Cross( upAxis, dir ).Normal;
        Vector3 forwardAxis = Vector3.Cross( dir, rightAxis ).Normal;

        for ( int i = 0; i < sides; i++ )
        {
            float angle1 = ((float)i / sides) * MathF.PI * 2f;
            float angle2 = ((float)(i + 1) / sides) * MathF.PI * 2f;

            // Plot the circle points
            Vector3 offset1 = (rightAxis * MathF.Cos( angle1 ) + forwardAxis * MathF.Sin( angle1 )) * radius;
            Vector3 offset2 = (rightAxis * MathF.Cos( angle2 ) + forwardAxis * MathF.Sin( angle2 )) * radius;

            Vector3 p1_start = start + offset1;
            Vector3 p1_end = end + offset1;
            Vector3 p2_start = start + offset2;
            Vector3 p2_end = end + offset2;

            // Face Normal pointing strictly outward
            Vector3 faceNormal = (offset1 + offset2).Normal; 

            int startIndex = verts.Count;

            // UV Mapping (wraps around X, stretches along Y)
            Vector2 uv_bl = new Vector2( (float)i / sides, 0 );
            Vector2 uv_br = new Vector2( (float)(i + 1) / sides, 0 );
            Vector2 uv_tl = new Vector2( (float)i / sides, length / 64f );
            Vector2 uv_tr = new Vector2( (float)(i + 1) / sides, length / 64f );

            verts.Add( new Vertex( p1_start, faceNormal, Vector3.Right, uv_bl ) ); // Bottom Left
            verts.Add( new Vertex( p2_start, faceNormal, Vector3.Right, uv_br ) ); // Bottom Right
            verts.Add( new Vertex( p1_end, faceNormal, Vector3.Right, uv_tl ) );   // Top Left
            verts.Add( new Vertex( p2_end, faceNormal, Vector3.Right, uv_tr ) );   // Top Right

            // Winding Order (Faces Outward)
            indices.Add( startIndex + 0 );
            indices.Add( startIndex + 1 );
            indices.Add( startIndex + 2 );

            indices.Add( startIndex + 1 );
            indices.Add( startIndex + 3 );
            indices.Add( startIndex + 2 );
        }
    }

    public Vector3 GetNearestPoint( Vector3 skaterPos )
    {
        Vector3 railVector = RailEnd - RailStart;
        float railLength = railVector.Length;
        Vector3 railDir = railVector.Normal;

        Vector3 skaterToStart = skaterPos - RailStart;
        float dotProduct = skaterToStart.Dot( railDir );
        float clampedDistance = Math.Clamp( dotProduct, 0f, railLength );

        return RailStart + (railDir * clampedDistance);
    }

    public Vector3 GetTangent()
    {
        return Transform.Rotation.Forward;
    }

    protected override void DrawGizmos()
    {
        Gizmo.Draw.Color = Color.Cyan;
        Gizmo.Draw.LineThickness = 4f;
        Gizmo.Draw.Line( RailStart, RailEnd );
    }
}
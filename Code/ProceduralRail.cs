using Sandbox;
using System;
using System.Linq;

public partial class ProceduralRail : Component, Component.ExecuteInEditor
{
    [Property, Description("Length of the rail")] 
    public float Length { get; set; } = 200f;
    
    [Property, Description("Height of the rail off the ground")] 
    public float Height { get; set; } = 30f;

    [Property, Description("How thick should the metal pipe be?")]
    public float Thickness { get; set; } = 0.15f; // Small number because base models are huge!

    [Property, Description("The base cylinder model")]
    public Model CylinderModel { get; set; }

    // The mathematical endpoints for the Grind Magnet
    public Vector3 RailStart => Transform.Position - (Transform.Rotation.Forward * (Length * 0.5f)) + (Vector3.Up * Height);
    public Vector3 RailEnd => Transform.Position + (Transform.Rotation.Forward * (Length * 0.5f)) + (Vector3.Up * Height);

    [Button( "Build Rail" )]
    public void BuildMesh()
    {
        if ( CylinderModel == null ) return;

        if ( !GameObject.IsValid() || !Active ) return;

        foreach ( var child in GameObject.Children.ToArray() )
        {
            child.Destroy();
        }

        float baseModelSize = 60f; 

        // 1. MAIN HORIZONTAL PIPE
        var pipe = new GameObject( true, "Visual_Pipe" );
        pipe.SetParent( GameObject );
        
        pipe.Transform.LocalRotation = Rotation.FromPitch( 90 ); 
        pipe.Transform.LocalPosition = (Vector3.Up * Height) - (Vector3.Forward * (Length * 0.5f));
        
        var pipeRenderer = pipe.AddComponent<ModelRenderer>();
        pipeRenderer.Model = CylinderModel;
        pipe.Transform.LocalScale = new Vector3( Thickness, Thickness, Length / baseModelSize ); 

        // 2. SUPPORT LEGS (THE PERFECT MATH ALIGNMENT)
        // The leg's actual diameter is (baseModelSize * Thickness). 
        // We need the radius (half of that) to inset the center point perfectly.
        float legRadius = (baseModelSize * Thickness) * 0.5f; 
        
        float baseSpawnPoint = (Length * 0.5f) - legRadius;

        SpawnLeg( -baseSpawnPoint, baseModelSize ); // Left leg
        SpawnLeg( baseSpawnPoint, baseModelSize );  // Right leg
    }

    private void SpawnLeg( float offsetPosition, float baseModelSize )
    {
        var leg = new GameObject( true, "Visual_Leg" );
        leg.SetParent( GameObject );
        
        leg.Transform.LocalPosition = Vector3.Forward * offsetPosition;
        
        var legRenderer = leg.AddComponent<ModelRenderer>();
        legRenderer.Model = CylinderModel;
        
        leg.Transform.LocalScale = new Vector3( Thickness, Thickness, Height / baseModelSize );
    }

    protected override void OnValidate()
    {
        if ( !Active ) return;
        BuildMesh();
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
        Gizmo.Draw.Color = Color.Green;
        Gizmo.Draw.LineThickness = 4f;
        Gizmo.Draw.Line( RailStart, RailEnd );
    }
}
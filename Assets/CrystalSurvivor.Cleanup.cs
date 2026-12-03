using System.Collections.Generic;
using UnityEngine;

// Everything the game builds at runtime (materials, meshes, textures, synthesized sounds) is
// registered here and destroyed with the component, so repeated Play sessions in the editor
// do not pile up orphaned objects.
public sealed partial class CrystalSurvivor
{
    private static readonly List<Object> ownedObjects = new();

    private static T Owned<T>(T created) where T : Object
    {
        ownedObjects.Add(created);
        return created;
    }

    private void OnDestroy()
    {
        foreach (Transform chunk in terrain.Values)
        {
            if (!chunk) continue;
            if (chunk.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh) Destroy(filter.sharedMesh);
            Transform channel = chunk.Find("Drainage channel");
            if (channel && channel.TryGetComponent<MeshFilter>(out var drain) && drain.sharedMesh) Destroy(drain.sharedMesh);
        }
        foreach (Object owned in ownedObjects)
            if (owned) Destroy(owned);
        ownedObjects.Clear();
        materials.Clear();
        toonMaterials.Clear();
        lowPolyMeshes.Clear();
        glyphIconCache.Clear();
        roundStyles.Clear();
    }
}

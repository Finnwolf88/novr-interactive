using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NOVR.MotionControls;

// Owns the local sleeve meshes and copied bones. The native pilot and the shared
// hand-material owner are borrowed; neither is destroyed or posed here.
internal sealed class PilotSleeves : IDisposable
{
    private readonly Transform _root;
    private readonly SkinnedMeshRenderer _source;
    private readonly Transform[] _sourceBones;
    private Transform[] _copies = Array.Empty<Transform>();
    private readonly SkinnedMeshRenderer?[] _sleeves = new SkinnedMeshRenderer?[2];
    private readonly PilotSleeveFade?[] _sleeveFades = new PilotSleeveFade?[2];
    private readonly PilotSleeveGeometry?[] _sleeveGeometry = new PilotSleeveGeometry?[2];
    private readonly float[] _sleeveBindRadius = new float[2];
    private readonly ArmPoseMath[] _armPoses = { new(), new() };
    private const int SupportCount = 4; // Two elbows followed by two shoulder backs.
    // Seat-relative inset measured against the FS-20 cushion. Keep the
    // closure behind the upholstery when either arm extends forward.
    private const float ShoulderBackOffset = .21f, ShoulderInset = .035f;
    private const int UpperArmSlot = 0, ForearmSlot = 1, HandSlot = 2;
    private readonly int[,] _arm = new int[2, 3];
    private readonly Vector3[,] _restPositions = new Vector3[2, 3];
    private readonly Quaternion[,] _restRotations = new Quaternion[2, 3];
    private readonly List<Mesh> _ownedMeshes = new();
    private readonly List<GameObject> _ownedObjects = new();
    private float _sleeveThickness = -1;

    internal int Count => _sleeves.Count(s => s != null);
    internal SkinnedMeshRenderer? Renderer(int side) => _sleeves[side];

    internal PilotSleeves(Transform root, SkinnedMeshRenderer source, PilotHandMaterials materials,
        BoneWeight[] weights, Vector2[] uv)
    {
        _root = root;
        _source = source;
        _sourceBones = source.bones ?? Array.Empty<Transform>();
        for (var side = 0; side < 2; side++)
        {
            var suffix = side == 0 ? "_L" : "_R";
            _arm[side, UpperArmSlot] = Array.FindIndex(_sourceBones, b => b != null && b.name == "upperarm" + suffix);
            _arm[side, ForearmSlot] = Array.FindIndex(_sourceBones, b => b != null && b.name == "forearm" + suffix);
            _arm[side, HandSlot] = Array.FindIndex(_sourceBones, b => b != null && b.name == "hand" + suffix);
        }
        try
        {
            Create(source.sharedMesh, weights, uv, materials);
            if (Count == 0)
                Dispose();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void ResetPoses()
    {
        foreach (var pose in _armPoses)
            pose.Reset();
    }

    internal void Update(int side, Transform glove, bool tracked, bool enabled,
        bool collective, float transitionProgress, Transform? view = null)
    {
        var sleeve = _sleeves[side];
        if (sleeve == null)
            return;
        var opacity = enabled && tracked && _source != null ? SolveArm(side, glove, collective, transitionProgress) : 0;
        // Keep solving through head turns. Looking away must not restart
        // elbow history or kick the wrist out of its grip.
        var visible = opacity;
        if (view != null && opacity > 0)
        {
            var shoulder = _copies[_arm[side, UpperArmSlot]].position;
            var back = _copies[_sourceBones.Length + 2 + side].position;
            visible *= SleeveComfort.ShoulderVisibility(view.position, shoulder, back);
        }
        // Stay continuous while a folded elbow or near-eye sleeve is hidden.
        // Release the bend history only when the tracked chain is broken.
        if (!tracked || !enabled)
            _armPoses[side].Reset();
        if (enabled)
            UpdateSleeveBounds(side);
        sleeve.enabled = _sleeveFades[side]?.Apply(visible) ?? visible > 0;
    }

    private void Create(Mesh source, BoneWeight[] weights, Vector2[] uv, PilotHandMaterials materials)
    {
        if (source == null || _sourceBones.Length == 0 || source.vertexCount > 20000 ||
            weights.Length != source.vertexCount || uv.Length != source.vertexCount)
            return;
        var sourceBindposes = source.bindposes;
        if (sourceBindposes == null || sourceBindposes.Length == 0)
            return;
        var vertices = PilotMeshData.ReadVectors(source, VertexAttribute.Position);
        if (vertices == null)
            return;
        var normals = PilotMeshData.ReadVectors(source, VertexAttribute.Normal) ?? Array.Empty<Vector3>();
        var indices = PilotMeshData.Indices(source);
        var points = Array.ConvertAll(vertices, SleeveVector);
        var sourceNormals = Array.ConvertAll(normals, SleeveVector);
        var coordinates = Array.ConvertAll(uv, v => new SleeveVector2(v.x, v.y));
        var skin = Array.ConvertAll(weights, w => new PilotSleeveGeometry.Skin(w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3, w.weight0, w.weight1, w.weight2, w.weight3));
        var scale = _source.transform.lossyScale;
        var metersPerUnit = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        _sleeveThickness = -1;
        _copies = new Transform[_sourceBones.Length + SupportCount];
        for (var i = 0; i < _copies.Length; i++)
        {
            var name = i < _sourceBones.Length
                ? (_sourceBones[i] != null ? _sourceBones[i].name : "missing bone " + i)
                : (i - _sourceBones.Length) switch
                {
                    0 => "left elbow support",
                    1 => "right elbow support",
                    2 => "left shoulder back",
                    _ => "right shoulder back"
                };
            _copies[i] = CreateChild("Sleeve " + name).transform;
        }
        var bindposes = new Matrix4x4[_copies.Length];
        for (var i = 0; i < bindposes.Length; i++)
            bindposes[i] = Matrix4x4.identity;
        Array.Copy(sourceBindposes, bindposes, Math.Min(sourceBindposes.Length, _sourceBones.Length));

        for (var side = 0; side < 2; side++)
        {
            var upper = _arm[side, UpperArmSlot];
            var fore = _arm[side, ForearmSlot];
            var hand = _arm[side, HandSlot];
            if (upper < 0 || fore < 0 || hand < 0 ||
                upper >= sourceBindposes.Length || fore >= sourceBindposes.Length || hand >= sourceBindposes.Length)
                continue;
            for (var joint = 0; joint < 3; joint++)
            {
                var rest = source.bindposes[_arm[side, joint]].inverse;
                _restPositions[side, joint] = rest.MultiplyPoint3x4(Vector3.zero);
                _restRotations[side, joint] = Quaternion.LookRotation(rest.MultiplyVector(Vector3.forward), rest.MultiplyVector(Vector3.up));
            }
            var support = _sourceBones.Length + side;
            bindposes[support] = Matrix4x4.TRS(_restPositions[side, ForearmSlot],
                Quaternion.Slerp(_restRotations[side, UpperArmSlot], _restRotations[side, ForearmSlot], .5f), Vector3.one).inverse;
            var back = support + 2;
            bindposes[back] = sourceBindposes[upper];
            var wrist = source.bindposes[hand].inverse;
            var frame = new PilotSleeveGeometry.Frame(SleeveVector(wrist.MultiplyPoint3x4(Vector3.zero)), SleeveVector(wrist.MultiplyVector(Vector3.right)), SleeveVector(wrist.MultiplyVector(Vector3.up)), SleeveVector(wrist.MultiplyVector(Vector3.forward)));
            var geometry = new PilotSleeveGeometry(points, sourceNormals, coordinates, skin, indices, upper, fore, hand, SleeveVector(source.bindposes[upper].inverse.MultiplyPoint3x4(Vector3.zero)), SleeveVector(source.bindposes[fore].inverse.MultiplyPoint3x4(Vector3.zero)), frame, metersPerUnit);
            _sleeveGeometry[side] = geometry;
            _sleeveBindRadius[side] = geometry.Radius;
            var mesh = new Mesh();
            _ownedMeshes.Add(mesh);
            mesh.name = "Fitted pilot sleeve";
            mesh.vertices = Array.ConvertAll(geometry.Positions, UnityVector);
            mesh.normals = Array.ConvertAll(geometry.Normals, UnityVector);
            mesh.uv = Array.ConvertAll(geometry.UV, v => new Vector2(v.X, v.Y));
            mesh.boneWeights = geometry.Weights.Select((original, index) =>
            {
                if (index >= geometry.ShoulderBackStart)
                    return new BoneWeight { boneIndex0 = back, weight0 = 1 };
                var w = original.SupportElbow(upper, fore, hand, support);
                return new BoneWeight { boneIndex0 = w.A, boneIndex1 = w.B, boneIndex2 = w.C, boneIndex3 = w.D, weight0 = w.X, weight1 = w.Y, weight2 = w.Z, weight3 = w.W };
            }).ToArray();
            mesh.bindposes = bindposes;
            mesh.subMeshCount = geometry.Triangles.Length;
            for (var sub = 0; sub < geometry.Triangles.Length; sub++)
                mesh.SetTriangles(geometry.Triangles[sub], sub);
            mesh.RecalculateTangents();
            var go = CreateChild(side == 0 ? "Pilot left sleeve" : "Pilot right sleeve");
            go.layer = (int)LayerHelper.Layers.Cockpit;
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.quality = SkinQuality.Bone4;
            renderer.sharedMesh = mesh;
            renderer.bones = _copies;
            renderer.rootBone = _copies[0];
            renderer.sharedMaterials = Array.ConvertAll(_source.sharedMaterials, m => materials.Sleeve(m));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.localBounds = source.bounds;
            renderer.updateWhenOffscreen = false;
            _sleeves[side] = renderer;
            _sleeveFades[side] = new PilotSleeveFade(renderer.sharedMaterials);
        }
    }

    internal void Resize(float thickness)
    {
        if (_sleeveThickness == thickness)
            return;
        _sleeveThickness = thickness;
        for (var side = 0; side < 2; side++)
        {
            var renderer = _sleeves[side];
            var geometry = _sleeveGeometry[side];
            if (renderer == null || geometry == null)
                continue;
            geometry.Resize(thickness);
            var mesh = renderer.sharedMesh;
            mesh.vertices = Array.ConvertAll(geometry.Positions, UnityVector);
            mesh.normals = Array.ConvertAll(geometry.Normals, UnityVector);
            mesh.RecalculateTangents();
        }
    }

    internal void UpdateBaseline(Vector3 shift)
    {
        // The aircraft can outlive the native pilot renderer during teardown,
        // and early exits or disposal leave _copies empty.
        if (_source == null || Count == 0 || _copies.Length < _sourceBones.Length + SupportCount)
            return;
        for (var i = 0; i < _sourceBones.Length; i++)
        {
            var sourceBone = _sourceBones[i];
            if (sourceBone == null || _copies[i] == null)
                continue;
            _copies[i].position = sourceBone.position + shift;
            _copies[i].rotation = sourceBone.rotation;
            _copies[i].localScale = sourceBone.lossyScale;
        }

        // Keep the native shoulder anchor, but solve from an immutable arm
        // reference. Native seated/head-turn animations must not become new
        // wrist-roll origins or change the IK lengths on the next frame.
        for (var side = 0; side < 2; side++)
        {
            var upper = _arm[side, UpperArmSlot];
            if (upper < 0 || _sleeves[side] == null || _sourceBones[upper] == null || _copies[upper] == null)
                continue;
            var shoulder = _copies[upper].position;
            for (var joint = 0; joint < 3; joint++)
            {
                var copy = _copies[_arm[side, joint]];
                if (copy == null)
                    continue;
                copy.position = shoulder + _source.transform.TransformVector(_restPositions[side, joint] - _restPositions[side, UpperArmSlot]);
                copy.rotation = _source.transform.rotation * _restRotations[side, joint];
                copy.localScale = _source.transform.lossyScale;
            }
            // In the rest pose both shoulder frames coincide.
            var back = _copies[_sourceBones.Length + 2 + side];
            back.SetPositionAndRotation(shoulder, _copies[upper].rotation);
            back.localScale = _copies[upper].localScale;
            UpdateElbowSupport(side);
        }

        foreach (var sleeve in _sleeves)
            if (sleeve != null)
            {
                sleeve.transform.position = _source.transform.position + shift;
                sleeve.transform.rotation = _source.transform.rotation;
                sleeve.transform.localScale = _source.transform.lossyScale;
            }
    }

    private static SleeveVector3 SleeveVector(Vector3 value) => new(value.x, value.y, value.z);
    private static Vector3 UnityVector(SleeveVector3 value) => new(value.X, value.Y, value.Z);
    private void UpdateSleeveBounds(int side)
    {
        var sleeve = _sleeves[side];
        if (sleeve == null || _source == null || _copies.Length < _sourceBones.Length + SupportCount)
            return;
        var u = _arm[side, UpperArmSlot];
        var f = _arm[side, ForearmSlot];
        var h = _arm[side, HandSlot];
        if (u < 0 || f < 0 || h < 0 || _copies[u] == null || _copies[f] == null || _copies[h] == null)
            return;
        // Skinned bounds use the root-bone space (Unity's inspector uses
        // actualRootBone.localToWorldMatrix), which can differ from the renderer.
        var space = sleeve.rootBone != null ? sleeve.rootBone : sleeve.transform;
        var matrix = space.worldToLocalMatrix;
        var a = matrix.MultiplyPoint3x4(_copies[u].position);
        var b = matrix.MultiplyPoint3x4(_copies[f].position);
        var c = matrix.MultiplyPoint3x4(_copies[h].position);
        var scale = _source.transform.lossyScale;
        var largest = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        // Include resized clothing, the solver's bounded extension and seam margin.
        var radius = Mathf.Max(ShoulderBackOffset + .07f, _sleeveBindRadius[side] * largest * Mathf.Max(1, _sleeveThickness) * ArmReachMath.MaximumScale + .02f);
        if (!SleeveBoundsMath.Axis(a.x, b.x, c.x, matrix.m00, matrix.m01, matrix.m02, radius, out var x, out var sx) || !SleeveBoundsMath.Axis(a.y, b.y, c.y, matrix.m10, matrix.m11, matrix.m12, radius, out var y, out var sy) || !SleeveBoundsMath.Axis(a.z, b.z, c.z, matrix.m20, matrix.m21, matrix.m22, radius, out var z, out var sz))
            return;
        sleeve.localBounds = new Bounds(new Vector3(x, y, z), new Vector3(sx, sy, sz));
    }

    private float SolveArm(int side, Transform glove, bool collective, float transitionProgress)
    {
        var upperIndex = _arm[side, UpperArmSlot];
        var forearmIndex = _arm[side, ForearmSlot];
        var handIndex = _arm[side, HandSlot];
        if (upperIndex < 0 || forearmIndex < 0 || handIndex < 0 ||
            _copies.Length < _sourceBones.Length + SupportCount || _sourceBones[upperIndex] == null)
            return 0;
        var upper = _copies[upperIndex];
        var forearm = _copies[forearmIndex];
        var hand = _copies[handIndex];
        if (upper == null || forearm == null || hand == null)
            return 0;
        var shoulder = upper.position;
        var target = glove.position;
        var upperLength = Vector3.Distance(upper.position, forearm.position);
        var forearmLength = Vector3.Distance(forearm.position, hand.position);
        var delta = target - shoulder;
        var distance = delta.magnitude;
        var reach = ArmReachMath.Evaluate(upperLength, forearmLength, distance);
        if (!reach.Valid || reach.Opacity <= 0 || !TrackedControllers.Finite(target))
            return 0;
        var direction = delta / distance;
        target = shoulder + direction * reach.Distance;
        distance = reach.Distance;
        upperLength *= reach.Scale;
        forearmLength *= reach.Scale;
        // Both bind axes run along local +Y. Stretch length only so reaching
        // forward cannot swell the upper arm or pull the cuff off the glove.
        var fit = new Vector3(1, reach.Scale, 1);
        upper.localScale = Vector3.Scale(upper.localScale, fit);
        forearm.localScale = Vector3.Scale(forearm.localScale, fit);
        var localDirection = _root!.InverseTransformDirection(direction);
        var localCuff = _root.InverseTransformDirection(glove.TransformDirection(Vector3.back));
        var bendLocal = _armPoses[side].Bend(
            side == 0, PoseVector(localDirection), PoseVector(localCuff), collective, transitionProgress, Time.unscaledDeltaTime);
        if (!ArmReachMath.Triangle(upperLength, forearmLength, distance, out var along, out var height))
            return 0;
        bendLocal = ArmPoseMath.ClearTorso(side == 0, PoseVector(localDirection), bendLocal, along, height);
        var bend = _root.TransformDirection(new Vector3(bendLocal.X, bendLocal.Y, bendLocal.Z));
        var elbow = shoulder + direction * along + bend * height;
        if (!TrackedControllers.Finite(elbow))
            return 0;
        var dorsalLocal = ArmPoseMath.HingeDorsal(side == 0, PoseVector(localDirection), bendLocal);
        var dorsal = _root.TransformDirection(new Vector3(dorsalLocal.X, dorsalLocal.Y, dorsalLocal.Z));
        var upperDirection = (elbow - shoulder).normalized;
        var foreDirection = (target - elbow).normalized;
        upper.rotation = Quaternion.LookRotation(dorsal, upperDirection);
        forearm.position = elbow;
        forearm.rotation = Quaternion.LookRotation(dorsal, foreDirection);
        // The selected pilot rig uses +Y along each arm bone and +Z dorsally.
        // The elbow hinge shares a little pronation. Most of the rotation
        // belongs below it, never all the way up at the shoulder seam.
        var roll = _armPoses[side].ForearmRoll(
            PoseVector(_root.InverseTransformDirection(foreDirection)),
            PoseVector(_root.InverseTransformDirection(forearm.forward)),
            PoseVector(_root.InverseTransformDirection(glove.up)));
        var cloth = SleeveComfort.ClothRoll(roll);
        upper.rotation = Quaternion.AngleAxis(cloth.upper, upperDirection) * upper.rotation;
        forearm.rotation = Quaternion.AngleAxis(cloth.forearm, foreDirection) * forearm.rotation;
        // Curve the back of the sleeve toward the seat, with the same roll as
        // the upper arm. When reaching behind the seat, remove the component
        // that would turn the fabric back through the arm.
        var back = _copies[_sourceBones.Length + 2 + side];
        var retreat = _root.TransformDirection(new Vector3(
            side == 0 ? ShoulderInset : -ShoulderInset, 0, -ShoulderBackOffset));
        retreat -= upperDirection * Mathf.Max(0, Vector3.Dot(retreat, upperDirection));
        back.SetPositionAndRotation(shoulder + retreat, upper.rotation);
        var wrist = Quaternion.LookRotation(glove.up, glove.forward);
        hand.SetPositionAndRotation(target, SleeveComfort.Cuff(forearm.rotation, wrist));
        UpdateElbowSupport(side);
        return reach.Opacity * SleeveComfort.FoldVisibility(Vector3.Dot(upperDirection, foreDirection), distance);
    }

    private void UpdateElbowSupport(int side)
    {
        if (_copies.Length < _sourceBones.Length + SupportCount)
            return;
        var upper = _copies[_arm[side, UpperArmSlot]];
        var forearm = _copies[_arm[side, ForearmSlot]];
        var support = _copies[_sourceBones.Length + side];
        if (upper == null || forearm == null || support == null)
            return;
        support.SetPositionAndRotation(forearm.position, Quaternion.Slerp(upper.rotation, forearm.rotation, .5f));
        support.localScale = forearm.localScale;
    }

    private static ArmPoseMath.Vector PoseVector(Vector3 value) => new(value.x, value.y, value.z);

    private GameObject CreateChild(string name)
    {
        var child = new GameObject(name);
        _ownedObjects.Add(child);
        child.transform.SetParent(_root, false);
        return child;
    }

    public void Dispose()
    {
        ResetPoses();
        for (var side = 0; side < 2; side++)
        {
            if (_sleeves[side] != null)
                _sleeves[side]!.enabled = false;
            _sleeves[side] = null;
            _sleeveFades[side] = null;
            _sleeveGeometry[side] = null;
        }
        foreach (var mesh in _ownedMeshes)
            Object.Destroy(mesh);
        _ownedMeshes.Clear();
        foreach (var child in _ownedObjects)
            Object.Destroy(child);
        _ownedObjects.Clear();
        _copies = Array.Empty<Transform>();
        _sleeveThickness = -1;
    }
}

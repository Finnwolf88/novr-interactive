using NOVR.MotionControls;
using UnityEngine;
using U = UnityEngine.Object;

internal static class SleeveResourceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var side in new[] { 1, 2 })
            foreach (var operation in new[] { "vertices", "tangents", "renderer", "sleeve material", "sleeve fade" })
            {
                var source = CreateSource();
                var before = U.Created.Count;
                ResourceFault.Operation = operation;
                ResourceFault.Occurrence = side;
                var failed = false;
                try
                {
                    using var unexpected = source.Create();
                }
                catch (InvalidOperationException error) when (error.Message == "Injected " + operation + " failure")
                {
                    failed = true;
                }
                finally
                {
                    ResourceFault.Operation = null;
                }
                check(failed, $"Sleeve {side} did not exercise failure at {operation}");
                var allocated = U.Created.Skip(before).ToArray();
                check(allocated.OfType<Mesh>().Count() == side, "Failure did not reach the expected first/second sleeve mesh");
                check(allocated.Where(o => o is Mesh or GameObject or SkinnedMeshRenderer).All(o => o.DestroyCount == 1),
                    "Sleeve construction rollback leaked or double-destroyed an owned resource");
                check(source.Root.Children.Count == 0, "Failed sleeves left copied bones or renderers under the borrowed root");
                source.CheckBorrowed(check);

                // Retry on the same native pilot, tracking root and material owner.
                before = U.Created.Count;
                var recovered = source.Create();
                check(recovered.Count == 2 && recovered.Renderer(0) != null && recovered.Renderer(1) != null,
                    "Rollback prevented a complete two-sleeve retry");
                check(recovered.Renderer(0)!.bones.All(bone => !source.Source.bones.Contains(bone)),
                    "Sleeves must pose copied bones rather than the native pilot");
                check(recovered.Renderer(0)!.sharedMaterials.Single() == source.Materials.Copy,
                    "Sleeve renderer lost the borrowed material owner's returned material");
                recovered.Dispose();
                recovered.Dispose();
                check(recovered.Count == 0 && source.Root.Children.Count == 0,
                    "Disposal did not remove both renderers and every copied bone");
                check(U.Created.Skip(before).Where(o => o is Mesh or GameObject or SkinnedMeshRenderer).All(o => o.DestroyCount == 1),
                    "Successful sleeve disposal must be complete and idempotent");
                source.CheckBorrowed(check);
            }

        var baseline = CreateSource();
        using var sleeves = baseline.Create();
        var shift = new Vector3(.12f, -.08f, .04f);
        sleeves.UpdateBaseline(shift);
        var renderer = sleeves.Renderer(0)!;
        check(renderer.quality == SkinQuality.Bone4 && sleeves.Renderer(1)!.quality == SkinQuality.Bone4,
            "Private sleeves must retain all influences even under low global skinning quality");
        for (var i = 0; i < baseline.Source.bones.Length; i++)
        {
            check(Vector3.Distance(renderer.bones[i].position, baseline.Source.bones[i].position + shift) < .00001f,
                "Copied bone baseline did not preserve the native pose plus seat shift");
            check(Quaternion.Angle(renderer.bones[i].rotation, baseline.Source.bones[i].rotation) < .08f,
                "Copied bone baseline changed native orientation");
            check(renderer.bones[i].localScale.Equals(baseline.Source.bones[i].lossyScale),
                "Copied bone baseline lost native scale");
        }
        check(Vector3.Distance(renderer.transform.position, baseline.Source.transform.position + shift) < .00001f,
            "Sleeve renderer baseline lost the native renderer offset");
        var restMesh = renderer.sharedMesh;
        var restWeights = restMesh.boneWeights;
        for (var i = 0; i < restMesh.vertices.Length; i++)
        {
            var w = restWeights[i];
            check(w.weight0 >= w.weight1 && w.weight1 >= w.weight2 && w.weight2 >= w.weight3,
                "Unity sleeve mesh must receive descending bone weights");
            Vector3 Skin(int bone) => (renderer.bones[bone].localToWorldMatrix * restMesh.bindposes[bone]).MultiplyPoint3x4(restMesh.vertices[i]);
            var skinned = Skin(w.boneIndex0) * w.weight0 + Skin(w.boneIndex1) * w.weight1 +
                Skin(w.boneIndex2) * w.weight2 + Skin(w.boneIndex3) * w.weight3;
            check(Vector3.Distance(skinned, baseline.Source.transform.TransformPoint(restMesh.vertices[i]) + shift) < .00001f,
                "Adding elbow support must preserve the fitted sleeve's rest surface exactly");
        }
        var copiedPositions = renderer.bones.Select(b => b.position).ToArray();
        var copiedRotations = renderer.bones.Select(b => b.rotation).ToArray();
        var nativeRotations = baseline.Source.bones.Select(b => b.rotation).ToArray();
        foreach (var index in new[] { 1, 2, 4, 5 })
        {
            baseline.Source.bones[index].rotation = Quaternion.Euler(160, -120, 85);
            baseline.Source.bones[index].position += new Vector3(.12f, -.07f, .19f);
        }
        sleeves.UpdateBaseline(shift);
        for (var i = 0; i < baseline.Source.bones.Length; i++)
        {
            check(Vector3.Distance(renderer.bones[i].position, copiedPositions[i]) < .00001f,
                "Native head-turn/arm animation changed the visual IK reference lengths");
            check(Quaternion.Angle(renderer.bones[i].rotation, copiedRotations[i]) < .08f,
                "Native animation changed the sleeve's wrist-roll reference");
            baseline.Source.bones[i].position = baseline.BonePositions[i];
            baseline.Source.bones[i].rotation = nativeRotations[i];
        }
        sleeves.Resize(.73f);
        var vertices = renderer.sharedMesh.vertices;
        sleeves.Resize(.73f);
        check(ReferenceEquals(vertices, renderer.sharedMesh.vertices), "Unchanged thickness should not rebuild the sleeve mesh");
        baseline.CheckBorrowed(check);

        var glove = new GameObject("borrowed glove").transform;
        glove.position = baseline.Source.bones[2].position + shift;
        sleeves.Update(0, glove, tracked: false, enabled: true, collective: false, transitionProgress: 1);
        check(!renderer.enabled, "Tracking loss must hide the sleeve");
        check(renderer.localBounds.size.x > 0 && renderer.localBounds.size.y > 0 && renderer.localBounds.size.z > 0,
            "Real sleeve bounds must enclose the copied arm even while tracking is absent");
        var supportIndex = baseline.Source.bones.Length;
        check(renderer.bones.Length == baseline.Source.bones.Length + 4 && renderer.sharedMesh.bindposes.Length == renderer.bones.Length,
            "Private elbow and shoulder supports must have matching owned bones and bind poses");
        check(restWeights.Count(w => w.boneIndex0 == supportIndex + 2 && w.weight0 == 1) == 9,
            "The eight-point rear shoulder ring and its closure must follow the seat-side support.");
        foreach (var collective in new[] { false, true })
            foreach (var lift in new[] { -.10f, 0f, .10f })
            {
                glove.position = baseline.Source.bones[0].position + shift + new Vector3(-.12f, -.26f + lift, .24f);
                glove.rotation = collective ? CollectiveHandPoses.Rotation(true) : Quaternion.Euler(0, 0, 90);
                sleeves.UpdateBaseline(shift);
                sleeves.Update(0, glove, tracked: true, enabled: true, collective: collective, transitionProgress: 1);
                var upper = renderer.bones[0];
                var fore = renderer.bones[1];
                var wrist = renderer.bones[2];
                var support = renderer.bones[supportIndex];
                check(Vector3.Distance(support.position, fore.position) < .00001f &&
                    Quaternion.Angle(support.rotation, Quaternion.Slerp(upper.rotation, fore.rotation, .5f)) < .08f,
                    "Elbow support must follow the solved hinge rather than native animation");
                check(Vector3.Dot(upper.up, (fore.position - upper.position).normalized) > .999f &&
                    Vector3.Dot(fore.up, (wrist.position - fore.position).normalized) > .999f,
                    "Both arm frames must follow their solved segment axes through collective travel");
                check(Vector3.Distance(wrist.position, glove.position) < .0001f,
                    "The sleeve correction must preserve a reachable authored glove socket");
                var solved = renderer.bones.Take(3).Select(b => (b.position, b.rotation)).ToArray();
                foreach (var index in new[] { 1, 2 })
                {
                    baseline.Source.bones[index].rotation = Quaternion.Euler(175, 120, -100);
                    baseline.Source.bones[index].position += new Vector3(.08f, .11f, -.07f);
                }
                sleeves.UpdateBaseline(shift);
                sleeves.Update(0, glove, tracked: true, enabled: true, collective: collective, transitionProgress: 1);
                for (var i = 0; i < 3; i++)
                    check(Vector3.Distance(renderer.bones[i].position, solved[i].position) < .00001f &&
                        Quaternion.Angle(renderer.bones[i].rotation, solved[i].rotation) < .08f,
                        "Native head-turn animation cannot leave a stationary tracked arm twisted");
                for (var i = 0; i < baseline.Source.bones.Length; i++)
                {
                    baseline.Source.bones[i].position = baseline.BonePositions[i];
                    baseline.Source.bones[i].rotation = nativeRotations[i];
                }
            }
        CheckSeatedArms(check, .245384f, .209613f, .64f, fs20: true);
        CheckSeatedArms(check, .300f, .270f, .74f);

        foreach (var sign in new[] { 1, -1 })
        {
            var previousCuff = Quaternion.identity;
            for (var degrees = 0; degrees <= 360; degrees++)
            {
                var twist = Quaternion.AngleAxis(sign * degrees, Vector3.up);
                var cuff = SleeveComfort.Cuff(Quaternion.identity, twist);
                var cloth = SleeveComfort.ClothRoll(sign * degrees);
                check(Quaternion.Angle(cuff, Quaternion.identity) < 70.1f &&
                      Quaternion.Angle(previousCuff, cuff) < 1.5f, "Cuff snapped or inverted during a full wrist turn.");
                check(MathF.Abs(cloth.upper) <= 12.01f && MathF.Abs(cloth.forearm) <= 64.01f,
                    "The wrist twisted the upper arm through its full range.");
                previousCuff = cuff;
            }
        }
        var copied = renderer.bones[0].position;
        U.Destroy(baseline.Source);
        sleeves.UpdateBaseline(shift * 2);
        check(renderer.bones[0].position.Equals(copied), "Destroyed native renderer must not supply a new baseline");

        // Issue #5: Early return in PilotSleeves.Create must leave no leaked objects
        // and UpdateBaseline/Update must never throw IndexOutOfRangeException.
        var mismatched = CreateSource();
        var beforeMismatch = U.Created.Count;
        using (var emptySleeves = new PilotSleeves(mismatched.Root, mismatched.Source, mismatched.Materials,
            Array.Empty<BoneWeight>(), mismatched.Source.sharedMesh.uv))
        {
            check(emptySleeves.Count == 0, "Mismatched bone weights abort sleeve creation cleanly");
            check(mismatched.Root.Children.Count == 0, "Aborted sleeve creation must not leak child bones under the borrowed root");
            emptySleeves.UpdateBaseline(shift);
            emptySleeves.Update(0, glove, tracked: true, enabled: true, collective: false, transitionProgress: 1);
            check(U.Created.Skip(beforeMismatch).Where(o => o is Mesh or GameObject or SkinnedMeshRenderer).All(o => o.DestroyCount == 1),
                "Aborted sleeve creation leaves no undisposed resources");
        }

        // Issue #21: Null entries in SkinnedMeshRenderer.bones must not crash sleeve
        // creation or per-frame baseline updates.
        var sparse = CreateSource();
        var paddedBones = new Transform[sparse.Source.bones.Length + 1];
        paddedBones[0] = null!;
        Array.Copy(sparse.Source.bones, 0, paddedBones, 1, sparse.Source.bones.Length);
        sparse.Source.bones = paddedBones;
        var paddedBindposes = new Matrix4x4[sparse.Source.sharedMesh.bindposes.Length + 1];
        paddedBindposes[0] = Matrix4x4.identity;
        Array.Copy(sparse.Source.sharedMesh.bindposes, 0, paddedBindposes, 1, sparse.Source.sharedMesh.bindposes.Length);
        sparse.Source.sharedMesh.bindposes = paddedBindposes;
        sparse.Source.sharedMesh.boneWeights = sparse.Source.sharedMesh.boneWeights
            .Select(w => new BoneWeight { boneIndex0 = w.boneIndex0 + 1, weight0 = w.weight0 })
            .ToArray();
        using (var sparseSleeves = sparse.Create())
        {
            check(sparseSleeves.Count == 2, "Null bone slots in SkinnedMeshRenderer.bones do not prevent sleeve creation");
            sparseSleeves.UpdateBaseline(shift);
            sparseSleeves.Update(0, glove, tracked: true, enabled: true, collective: false, transitionProgress: 1);
        }

        // Issue #46: Shoulder cap triangles must append to the submesh that owns
        // the arm/shoulder vertices rather than hardcoding submesh 0.
        var multiVerts = new List<SleeveVector3>();
        var multiNormals = new List<SleeveVector3>();
        var multiUv = new List<SleeveVector2>();
        var multiSkin = new List<PilotSleeveGeometry.Skin>();
        var submesh1Tris = new List<int>();
        const int capSides = 12;
        var capLevels = new[] { -.43f, -.3f, -.18f, -.10f, -.04f, 0f };
        for (var ring = 0; ring < capLevels.Length; ring++)
            for (var i = 0; i <= capSides; i++)
            {
                var angle = i * MathF.Tau / capSides;
                var n = new SleeveVector3(MathF.Cos(angle), 0, MathF.Sin(angle));
                multiVerts.Add(new SleeveVector3(n.X * .047f, capLevels[ring], n.Z * .036f));
                multiNormals.Add(n);
                multiUv.Add(new SleeveVector2(i / (float)capSides, ring / 5f));
                multiSkin.Add(ring < 2
                    ? new PilotSleeveGeometry.Skin(4, 1, 0, 0, .7f, .3f, 0, 0)
                    : new PilotSleeveGeometry.Skin(5, 6, 1, 0, ring == 5 ? .5f : .7f, ring == 5 ? .3f : 0, ring == 5 ? .2f : .3f, 0));
                if (ring > 0 && i < capSides)
                {
                    var a = (ring - 1) * (capSides + 1) + i;
                    var b = ring * (capSides + 1) + i;
                    submesh1Tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
            }
        var multiGeometry = new PilotSleeveGeometry(
            multiVerts.ToArray(), multiNormals.ToArray(), multiUv.ToArray(), multiSkin.ToArray(),
            new[] { Array.Empty<int>(), submesh1Tris.ToArray() },
            4, 5, 6, new SleeveVector3(0, -.45f, 0), new SleeveVector3(0, -.22f, 0),
            new PilotSleeveGeometry.Frame(SleeveVector3.Zero, SleeveVector3.UnitX, SleeveVector3.UnitY, SleeveVector3.UnitZ), 1);
        check(multiGeometry.Triangles[0].Length == 0 && multiGeometry.Triangles[1].Length > submesh1Tris.Count,
            "Shoulder cap triangles must be appended to the submesh owning the shoulder rim, not hardcoded to submesh 0");
    }

    private static void CheckSeatedArms(Action<bool, string> check, float upper, float forearm, float extended, bool fs20 = false)
    {
        var pilot = CreateSource(upper, forearm, fs20 ? .155814f : .20f);
        using var sleeves = pilot.Create();
        var length = upper + forearm;
        var shift = new Vector3(.12f, -.08f, .04f);
        var center = pilot.Source.transform.position + shift;
        var view = new GameObject("tracked eyes").transform;
        var gloves = new[] { new GameObject("left glove").transform, new GameObject("right glove").transform };
        var shoulders = new[] { pilot.BonePositions[0] + shift, pilot.BonePositions[3] + shift };
        var renderers = new[] { sleeves.Renderer(0)!, sleeves.Renderer(1)! };
        var elbows = new Vector3[2];
        var targets = new Vector3[2];
        var opacity = new float[2];
        void Place(Vector3 rightOffset)
        {
            targets[0] = shoulders[0] + new Vector3(-rightOffset.x, rightOffset.y, rightOffset.z);
            targets[1] = shoulders[1] + rightOffset;
            for (var side = 0; side < 2; side++)
                gloves[side].SetPositionAndRotation(targets[side], Quaternion.Euler(0, 0, side == 0 ? 90 : -90));
        }
        void Draw(bool tracked = true, bool enabled = true)
        {
            // Match the two-hand render loop. Both arms share one baseline.
            sleeves.UpdateBaseline(shift);
            for (var side = 0; side < 2; side++)
            {
                sleeves.Update(side, gloves[side], tracked, enabled, false, 1, view);
                opacity[side] = PilotSleeveFade.LastOpacity;
            }
        }
        void CheckVisible(string context, bool capture)
        {
            Draw();
            for (var side = 0; side < 2; side++)
            {
                var renderer = renderers[side];
                var elbow = renderer.bones[side * 3 + 1].position;
                var wrist = renderer.bones[side * 3 + 2].position;
                var label = $"{length:0.000} m arm {side}, {context}";
                check(renderer.enabled, $"{label} disappeared.");
                check(Vector3.Distance(renderer.bones[side * 3].position, shoulders[side]) < .0001f,
                    $"{label} moved the shoulder away from its seat anchor.");
                var upperBone = renderer.bones[side * 3];
                var back = renderer.bones[pilot.Source.bones.Length + 2 + side];
                var retreat = back.position - shoulders[side];
                check(Vector3.Dot(retreat, upperBone.up) < .0001f &&
                      Quaternion.Angle(back.rotation, upperBone.rotation) < .08f,
                    $"{label} folded the shoulder panel through the arm or twisted the seam.");
                check(upperBone.localScale.x == 1 && upperBone.localScale.z == 1 &&
                      renderer.bones[side * 3 + 1].localScale.x == 1 && renderer.bones[side * 3 + 1].localScale.z == 1,
                    $"{label} changed the sleeve width while extending the arm.");
                check(TrackedControllers.Finite(elbow) && Vector3.Distance(wrist, targets[side]) < .0005f,
                    $"{label} lost the tracked wrist or produced an invalid elbow.");
                check(Vector3.Distance(gloves[side].position, targets[side]) < .00001f,
                    $"{label} moved the tracked glove.");
                if (capture)
                    elbows[side] = elbow;
                else
                    check(Vector3.Distance(elbow, elbows[side]) < .0001f, $"{label} moved a stationary elbow.");
            }
        }
        void CheckGaze(string pose, bool fullOpacity = false)
        {
            sleeves.ResetPoses();
            view.rotation = Quaternion.identity;
            CheckVisible(pose + " facing forward", true);
            var initialOpacity = opacity.ToArray();
            if (fullOpacity)
                check(initialOpacity.All(value => value >= .999f), $"{pose} faded in normal reach.");
            foreach (var (name, look) in new[]
            {
                ("down", Quaternion.Euler(90, 0, 0)),
                ("left", Quaternion.Euler(0, -90, 0)),
                ("right", Quaternion.Euler(0, 90, 0)),
                ("at left shoulder", Quaternion.LookRotation(shoulders[0] - view.position, Vector3.up)),
                ("at right shoulder", Quaternion.LookRotation(shoulders[1] - view.position, Vector3.up)),
                ("forward again", Quaternion.identity)
            })
            {
                view.rotation = look;
                CheckVisible(pose + " looking " + name, false);
                for (var side = 0; side < 2; side++)
                    check(MathF.Abs(opacity[side] - initialOpacity[side]) < .0001f, $"{pose} changed opacity looking {name}.");
            }
            Draw(tracked: false);
            check(renderers.All(r => !r.enabled), "Tracking loss left a sleeve visible.");
            CheckVisible(pose + " on tracking recovery", false);
        }

        // Short and tall seated pilots, upright and leaning slightly forward.
        // Include a hand at the side, a close retraction and both sides of
        // straight reach before going beyond the native pilot's arm length.
        var reach = new Vector3(.04f, -.14f, .5f).normalized;
        var sideRest = new Vector3(.055f, -.46f, .035f).normalized;
        foreach (var eyes in new[] { new Vector3(0, .24f, .09f), new Vector3(.025f, .19f, .17f) })
        foreach (var offset in new[]
        {
            new Vector3(-.05f, -.20f, .37f),
            sideRest * (length - .02f), sideRest * (length + .04f),
            reach * .16f, reach * .18f,
            reach * (length - .01f), reach * length, reach * (length + .01f),
            reach * (extended - .04f), reach * extended
        })
        {
            Place(offset);
            view.position = center + eyes;
            CheckGaze($"{offset.magnitude:0.000} m reach, seated height {eyes.y:0.00}", fullOpacity: true);
        }

        Place(reach * .40f);
        for (var side = 0; side < 2; side++)
        {
            view.position = shoulders[side] + new Vector3(0, .06f, .03f);
            Draw();
            check(!renderers[side].enabled, "Leaning into the sleeve displayed the shoulder cap.");
            view.position = renderers[side].bones[pilot.Source.bones.Length + 2 + side].position;
            Draw();
            check(!renderers[side].enabled, "A close lean through the rear seam must hide the sleeve.");
        }
        view.position = center + new Vector3(0, .24f, .09f);
        Draw(enabled: false);
        check(renderers.All(r => !r.enabled) && gloves.All(g => g.gameObject.DestroyCount == 0),
            "Gloves-only mode must leave the gloves alone.");
        foreach (var invalid in new[] { new Vector3(.02f, -.04f, .07f), Vector3.zero,
            Vector3.forward * 1.30f, new Vector3(float.NaN, 0, 0) })
        {
            Place(invalid);
            Draw();
            check(renderers.All(r => !r.enabled), "A folded, excessive or invalid reach left a sleeve visible.");
            Place(reach * .40f);
            CheckVisible("recovery from unusable reach", true);
        }
        if (fs20)
        {
            // Measured 0.35 FS-20 bind pose and saved Slot 1 wrist sockets.
            // Lean moves the torso and eyes together, keeping both grips fixed.
            var cockpit = center + new Vector3(0, .258822f, .056646f);
            var neutralShift = shift;
            foreach (var lean in new[] { 0f, .05f })
            foreach (var throttle in new[] { -.06f, 0f, .06f })
            {
                shift = neutralShift + Vector3.back * lean;
                view.position = cockpit + Vector3.back * lean;
                for (var side = 0; side < 2; side++)
                    shoulders[side] = pilot.BonePositions[side * 3] + shift;
                targets[0] = cockpit + new Vector3(-.323228f, -.306305f, .484596f + throttle);
                targets[1] = cockpit + new Vector3(.329307f, -.381154f, .394536f);
                gloves[0].SetPositionAndRotation(targets[0], Quaternion.identity);
                gloves[1].SetPositionAndRotation(targets[1], Fs20HandPoses.StickRotation(false));
                CheckGaze($"FS-20 throttle offset {throttle:0.00} m, backward lean {lean:0.00} m", fullOpacity: true);
                for (var side = 0; side < 2; side++)
                    check(renderers[side].bones[pilot.Source.bones.Length + 2 + side].position.z < shoulders[side].z - .20f,
                        "The FS-20 shoulder panel must extend toward the back of the seat through the throttle sweep.");
            }
        }
        pilot.CheckBorrowed(check);
    }

    private sealed record SleeveSource(Transform Root, SkinnedMeshRenderer SourceRenderer, PilotHandMaterials Materials,
        Vector3[] Vertices, Vector3[] BonePositions)
    {
        internal SkinnedMeshRenderer Source => SourceRenderer;
        internal PilotSleeves Create() => new(Root, Source, Materials, Source.sharedMesh.boneWeights, Source.sharedMesh.uv);
        internal void CheckBorrowed(Action<bool, string> check)
        {
            check(Root.gameObject.DestroyCount == 0 && Source.DestroyCount == 0 && Source.transform.gameObject.DestroyCount == 0,
                "Sleeve owner destroyed a borrowed tracking root or native pilot");
            check(Source.sharedMesh.DestroyCount == 0 && Source.sharedMaterials[0].DestroyCount == 0 && Materials.Copy.DestroyCount == 0,
                "Sleeve owner destroyed a borrowed source mesh or material");
            check(Source.sharedMesh.vertices.SequenceEqual(Vertices) && Source.bones.Select(b => b.position).SequenceEqual(BonePositions),
                "Sleeve construction, resizing, or disposal mutated native mesh/bone data");
            check(Source.quality == SkinQuality.Bone1, "Private sleeves must not change the borrowed renderer's skinning quality");
        }
    }

    private static SleeveSource CreateSource(float upper = .30f, float forearm = .30f, float shoulderOffset = .20f)
    {
        ResourceFault.Operation = null;
        var root = new GameObject("borrowed tracking root").transform;
        var native = new GameObject("borrowed native pilot").AddComponent<SkinnedMeshRenderer>();
        native.quality = SkinQuality.Bone1;
        native.transform.position = new Vector3(2, 3, 4);
        native.sharedMaterials = new[] { new Material() };
        var bones = new List<Transform>();
        var positions = new List<Vector3>();
        var weights = new List<BoneWeight>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        var bindposes = new List<Matrix4x4>();
        for (var side = 0; side < 2; side++)
        {
            var x = side == 0 ? -shoulderOffset : shoulderOffset;
            foreach (var (name, y) in new[] { ("upperarm", 0f), ("forearm", upper), ("hand", upper + forearm) })
            {
                var bone = new GameObject(name + (side == 0 ? "_L" : "_R")).transform;
                bone.SetParent(native.transform, false);
                bone.localPosition = new Vector3(x, y, 0);
                bones.Add(bone);
                bindposes.Add(Matrix4x4.TRS(bone.localPosition, Quaternion.identity, Vector3.one).inverse);
            }
            var start = positions.Count;
            for (var ring = 0; ring < 2; ring++)
                for (var segment = 0; segment < 8; segment++)
                {
                    var angle = segment * MathF.PI / 4;
                    positions.Add(new(x + .05f * MathF.Cos(angle), ring == 0 ? .05f : upper + forearm - .02f, .05f * MathF.Sin(angle)));
                    weights.Add(new BoneWeight { boneIndex0 = side * 3 + ring, weight0 = 1 });
                    uv.Add(new(segment / 8f, ring));
                    var next = (segment + 1) % 8;
                    if (ring == 0)
                        indices.AddRange(new[] { start + segment, start + next, start + 8 + next, start + segment, start + 8 + next, start + 8 + segment });
                }
        }
        native.bones = bones.ToArray();
        native.rootBone = native.bones[0];
        native.sharedMesh = new Mesh
        {
            vertices = positions.ToArray(),
            normals = positions.Select(_ => Vector3.forward).ToArray(),
            uv = uv.ToArray(),
            boneWeights = weights.ToArray(),
            bindposes = bindposes.ToArray(),
            triangles = indices.ToArray(),
            subMeshCount = 1
        };
        return new(root, native, new PilotHandMaterials(), positions.ToArray(), bones.Select(b => b.position).ToArray());
    }
}

namespace NOVR.MotionControls
{
    // Native mesh readback, shared material creation and shader alpha evaluation
    // are boundaries. Resource ownership, mesh fitting and bounds are real code.
    internal static class PilotMeshData
    {
        internal static Vector3[]? ReadVectors(Mesh mesh, UnityEngine.Rendering.VertexAttribute attribute) =>
            attribute == UnityEngine.Rendering.VertexAttribute.Position ? mesh.vertices : mesh.normals;
        internal static int[][] Indices(Mesh mesh) => new[] { mesh.triangles };
    }
    internal sealed class PilotHandMaterials
    {
        internal readonly Material Copy = new();
        internal Material Sleeve(Material source)
        {
            ResourceFault.Check("sleeve material");
            return Copy;
        }
    }
    internal sealed class PilotSleeveFade
    {
        internal static float LastOpacity { get; private set; }
        internal PilotSleeveFade(Material[] materials) => ResourceFault.Check("sleeve fade");
        internal bool Apply(float opacity)
        {
            LastOpacity = opacity;
            return opacity > .001f;
        }
    }
    internal static class TrackedControllers
    {
        internal static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}

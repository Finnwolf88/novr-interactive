using System;
using NOVR.MotionControls;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace NOVR.Rendering;

// Warm only NOVR's common variants during startup/menu frames. No global
// keywords, render targets, dummy draws, or application-wide warmup.
// Owners still get private material copies to tint, fade and destroy.
internal sealed class VrShaderWarmup : MonoBehaviour
{
    private static VrShaderWarmup? _owner;
    private ShaderVariantCollection? _variants;
    private Material? _control, _depth;
    private int _step, _attempts;
    private bool _finished;

    internal static Material? CopyControl() => Copy(_owner != null ? _owner._control : null);
    internal static Material? CopyDepth() => Copy(_owner != null ? _owner._depth : null);
    private static Material? Copy(Material? template) =>
        template != null && template.shader != null ? new Material(template) : null;

    private void Update()
    {
        if (_finished || !XRSettings.enabled || GameManager.gameState is GameState.SinglePlayer or GameState.Multiplayer)
            return;
        if (_owner != null && !ReferenceEquals(_owner, this))
            return;
        _owner = this;
        try
        {
            Advance();
        }
        catch (Exception error)
        {
            // Unsupported variants must never prevent the normal on-demand path.
            Debug.LogWarning("[NOVR] Skipping remaining VR shader warmup. " + error.Message);
            Finish();
        }
    }

    private void Advance()
    {
        switch (_step++)
        {
            case 0:
                _variants = new ShaderVariantCollection { name = "NOVR cockpit and UI" };
                return;
            case 1:
                _control = CockpitMaterials.Opaque("NOVR control template", Color.white);
                var pass = _control.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal)
                    ? PassType.ScriptableRenderPipeline : PassType.Normal;
                Add(_control.shader, pass);
                if (pass == PassType.ScriptableRenderPipeline)
                    Add(_control.shader, pass, "INSTANCING_ON");
                return;
            case 2:
                _depth = PilotHandUiDepth.CreateDepthMaterial("NOVR UI depth template");
                if (_depth != null)
                {
                    // UI proxies for both the hands and the flight controls.
                    Add(_depth.shader, PassType.ScriptableRenderPipeline, "_RECEIVE_SHADOWS_OFF",
                        "_SPECULARHIGHLIGHTS_OFF", "_ENVIRONMENTREFLECTIONS_OFF");
                    // Standard URP pilot materials used by the glove recipe.
                    Add(_depth.shader, PassType.ScriptableRenderPipeline, "_NORMALMAP");
                }
                return;
            case 3:
                Add(CockpitWidgetDepthMaterial.FontShader, PassType.Normal);
                return;
            case 4:
                Add(Shader.Find("UI/Default"), PassType.Normal);
                return;
            case 5:
                Add(Shader.Find("Universal Render Pipeline/Particles/Lit"), PassType.ScriptableRenderPipeline,
                    "_SURFACE_TYPE_TRANSPARENT");
                return;
        }
        // One variant per frame. Some graphics backends cannot make progress
        // on stripped variants, so a stalled collection must retire too.
        var variants = _variants;
        if (variants == null || variants.variantCount == 0 || ++_attempts > 2 * variants.variantCount + 2 ||
            variants.WarmUpProgressively(1))
            Finish();
    }

    private void Add(Shader? shader, PassType pass, params string[] keywords)
    {
        if (shader == null || !shader.isSupported)
            return;
        try { _variants!.Add(new ShaderVariantCollection.ShaderVariant(shader, pass, keywords)); }
        catch (ArgumentException) { } // Not included in this player's stripped shader set.
    }

    private void Finish()
    {
        if (_variants != null)
        {
            Debug.Log($"[NOVR] VR shader warmup {_variants.warmedUpVariantCount}/{_variants.variantCount} variants.");
            Destroy(_variants);
        }
        _variants = null;
        _finished = true;
    }

    private void OnDisable()
    {
        if (ReferenceEquals(_owner, this))
            _owner = null;
        if (_variants != null) Destroy(_variants);
        if (_control != null) Destroy(_control);
        if (_depth != null) Destroy(_depth);
        _variants = null;
        _control = _depth = null;
        _step = _attempts = 0;
        _finished = false;
    }
}

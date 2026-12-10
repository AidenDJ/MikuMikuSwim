using UnityEngine;
namespace MikuPlayerReplacer
{
    internal static class ModelEmission
    {
        public static void Apply(Material m,float fill,float highlight)
        {
            Texture tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            if(tex==null&&highlight>0f)tex=Texture2D.whiteTexture;
            if(tex==Texture2D.whiteTexture)fill=0f;
            float strength = fill + highlight;
            if (m.HasProperty("_GlowStrength"))
            {
                // Game suit shader (MarmosetUBER): the glow channel multiplies the
                // _Illum texture by _GlowStrength, so pointing _Illum at the albedo
                // keeps each part glowing in its own painted colour.
                if (tex != null && strength > 0f)
                {
                    if (m.HasProperty("_EnableGlow"))
                    {
                        m.SetFloat("_EnableGlow", 1f);
                    }
                    if (m.HasProperty("_Illum"))
                    {
                        m.SetTexture("_Illum", tex);
                    }
                    if (m.HasProperty("_GlowColor"))
                    {
                        m.SetColor("_GlowColor", m.HasProperty("_Color")?m.color:Color.white);
                    }
                    m.SetFloat("_GlowStrength", strength);
                    if (m.HasProperty("_GlowStrengthNight"))
                    {
                        m.SetFloat("_GlowStrengthNight", strength);
                    }
                    if (m.HasProperty("_GlowUVfromVC"))
                    {
                        m.SetFloat("_GlowUVfromVC", 0f);
                    }
                    m.EnableKeyword("MARMO_EMISSION");
                }
                else
                {
                    m.SetFloat("_GlowStrength", 0f);
                    if (m.HasProperty("_GlowStrengthNight"))
                    {
                        m.SetFloat("_GlowStrengthNight", 0f);
                    }
                    m.DisableKeyword("MARMO_EMISSION");
                }
                return;
            }
            // Standard shader fallback: emission map x colour.
            if (m.HasProperty("_EmissionColor"))
            {
                if (tex != null && strength > 0f)
                {
                    if (m.HasProperty("_EmissionMap"))
                    {
                        m.SetTexture("_EmissionMap", tex);
                    }
                    m.SetColor("_EmissionColor", (m.HasProperty("_Color")?m.color:Color.white)*strength);
                    m.EnableKeyword("_EMISSION");
                }
                else
                {
                    m.SetColor("_EmissionColor", Color.black);
                    m.DisableKeyword("_EMISSION");
                }
            }
                }
    }
}

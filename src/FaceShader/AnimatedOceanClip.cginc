#ifndef MMS_ANIMATED_OCEAN_CLIP
#define MMS_ANIMATED_OCEAN_CLIP

sampler2D _MMSOceanDisplacement;
float4 _MMSOceanWaterline;

float MmsWaterHeight(float3 world, float fallback)
{
    if (_MMSOceanWaterline.x <= 0) return fallback;
    float2 view = _WorldSpaceCameraPos.xz;
    float2 position = world.xz;
    float strength = saturate((200 - distance(position, view)) / 192);
    float3 wave = tex2Dlod(_MMSOceanDisplacement, float4(position * _MMSOceanWaterline.x, 0, 0)).rgb;
    position = world.xz - wave.xz * (strength * .01);
    strength = saturate((200 - distance(position, view)) / 192);
    wave = tex2Dlod(_MMSOceanDisplacement, float4(position * _MMSOceanWaterline.x, 0, 0)).rgb;
    return _MMSOceanWaterline.y + wave.y * (strength * .01);
}

#endif

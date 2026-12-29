float _SkiFlex;
float3 FlexSki(float3 pos)
{
    // The deck stays rigid between the binding screws.
    float span = saturate((abs(pos.z) - .26) / .54);
    pos.y += _SkiFlex * span * span;
    return pos;
}

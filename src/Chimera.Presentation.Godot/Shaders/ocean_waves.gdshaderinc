// Shared 8-cascade trochoidal Gerstner + KdV sech^2 rogue soliton wave evaluator
// Matches Chimera.Core.Physics.Hydrology.SpectralOceanField for 60Hz CPU/GPU parity.

vec3 compute_spectral_ocean_wave(
    vec2 wp,
    float world_y,
    float sim_time,
    float p_sea_level_y,
    vec2 wind_dir,
    float swell_amp,
    float steepness,
    float rogue_amp,
    out vec3 out_normal,
    out float out_foam,
    out float out_sss)
{
    // Subterranean pools well below sea level stay calm; open surface sea chunks roll freely.
    float open_sea_mask = smoothstep(p_sea_level_y - 3.5, p_sea_level_y - 0.35, world_y);
    float eff_swell = swell_amp * open_sea_mask;
    float eff_rogue = rogue_amp * open_sea_mask;

    vec2 wdir = length(wind_dir) > 0.001 ? normalize(wind_dir) : vec2(1.0, 0.0);
    float base_angle = atan(wdir.y, wdir.x);

    const float rel_angles[8] = float[8](0.00, 0.24, -0.31, 0.52, -0.68, 0.88, -1.05, 1.32);
    const float wl_ratios[8] = float[8](1.00, 0.64, 0.43, 0.29, 0.19, 0.12, 0.075, 0.045);
    const float weights[8] = float[8](0.34, 0.22, 0.15, 0.10, 0.07, 0.05, 0.04, 0.03);

    float dom_wl = clamp(18.0 + eff_swell * 9.0, 14.0, 140.0);
    float sum_ak = 0.0;
    for (int i = 0; i < 8; i++) {
        float wl = max(2.5, dom_wl * wl_ratios[i]);
        float amp = eff_swell * weights[i];
        sum_ak += amp * (6.2831853 / wl);
    }
    float safe_q_scale = (sum_ak * steepness > 0.92) ? (0.92 / max(0.0001, sum_ak * max(0.0001, steepness))) : 1.0;

    vec3 disp = vec3(0.0);
    vec3 tx = vec3(1.0, 0.0, 0.0);
    vec3 tz = vec3(0.0, 0.0, 1.0);
    float jac_sum = 0.0;

    for (int i = 0; i < 8; i++) {
        float ang = base_angle + rel_angles[i];
        vec2 d = vec2(cos(ang), sin(ang));
        float wl = max(2.5, dom_wl * wl_ratios[i]);
        float k = 6.2831853 / wl;
        float omega = sqrt(9.81 * k) * (1.0 + float(i) * 0.04);
        float a = eff_swell * weights[i];
        float q = clamp((steepness * safe_q_scale) / max(0.05, a * k * 8.0), 0.0, 0.90 / max(0.0001, a * k * 8.0));

        float phase = k * dot(d, wp) - omega * sim_time;
        float cp = cos(phase);
        float sp = sin(phase);
        float qa = q * a;

        disp.x += qa * d.x * cp;
        disp.z += qa * d.y * cp;
        disp.y += a * sp;

        float qak = qa * k;
        float ak = a * k;
        tx += vec3(-qak * d.x * d.x * sp, ak * d.x * cp, -qak * d.x * d.y * sp);
        tz += vec3(-qak * d.x * d.y * sp, ak * d.y * cp, -qak * d.y * d.y * sp);
        jac_sum += qak * sp;
    }

    float rogue_boost = 0.0;
    if (eff_rogue > 0.05) {
        float h_ref = 60.0;
        float c_sol = sqrt(9.81 * h_ref) * (1.0 + eff_rogue / (2.0 * h_ref));
        float proj = dot(wdir, wp);
        float traveled = mod(proj - c_sol * sim_time, 420.0);
        if (traveled < 0.0) traveled += 420.0;
        traveled -= 210.0;
        float w_scale = sqrt(min(0.025, (3.0 * eff_rogue) / (4.0 * h_ref * h_ref * h_ref) + 0.0018));
        float arg = clamp(w_scale * traveled, -12.0, 12.0);
        float ch = cosh(arg);
        float sech2 = 1.0 / (ch * ch);
        float th = tanh(arg);
        disp.y += eff_rogue * sech2;
        float deta = -2.0 * eff_rogue * w_scale * sech2 * th;
        tx.y += deta * wdir.x;
        tz.y += deta * wdir.y;
        rogue_boost = sech2;
    }

    vec3 nrm = normalize(cross(tz, tx));
    if (nrm.y < 0.0) nrm = -nrm;
    out_normal = nrm;

    float jac = 1.0 - jac_sum;
    float crest_foam = clamp((0.45 - jac) / 0.35, 0.0, 1.0);
    out_foam = clamp(max(crest_foam, rogue_boost * 0.85), 0.0, 1.0) * open_sea_mask;
    out_sss = clamp((disp.y / max(0.4, eff_swell + eff_rogue * 0.5)) * 0.5 + 0.25, 0.0, 1.0) * open_sea_mask;
    return disp;
}

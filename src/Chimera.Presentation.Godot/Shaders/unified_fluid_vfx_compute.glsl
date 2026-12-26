#[compute]
#version 450

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

struct CellData {
    vec4 d0; // x=velX, y=velZ, z=waterH, w=tempK
    vec4 d1; // x=moistureM, y=looseSedS, z=suspSilt, w=deformD
    vec4 d2; // x=turfLock, y=terrainY, z=airborneDust, w=steamInt
    vec4 d3; // x=frostInt, y=0, z=0, w=0
};

struct ImpulseData {
    vec4 p0; // x=worldX, y=worldZ, z=radiusOrArea, w=forceOrDeltaH
    vec4 p1; // x=deltaTempK, y=velX, z=velZ, w=kind (0=SliderImpulse, 1=GroundContact)
};

layout(set = 0, binding = 0, std430) readonly buffer SrcCells {
    CellData cells[];
} src_buf;

layout(set = 0, binding = 1, std430) writeonly buffer DstCells {
    CellData cells[];
} dst_buf;

layout(set = 0, binding = 2, std430) readonly buffer Impulses {
    ImpulseData items[];
} imp_buf;

layout(set = 0, binding = 3, std430) writeonly buffer OutField {
    uint rgba[];
} out_field;

layout(set = 0, binding = 4, std430) writeonly buffer OutThermal {
    uint rgba[];
} out_thermal;

layout(set = 0, binding = 5, std140) uniform Params {
    uvec4 dims;    // x=gridSize, y=impulseCount
    vec4 env;      // x=dt, y=cellSpacing, z=originX, w=originZ
    vec4 weather;  // x=windX, y=windZ, z=rainRate
} u_params;

float apply_thermo_impulse(float curTempK, float deltaTK, float humidity01) {
    float h = clamp(humidity01, 0.0, 1.0);
    float effDelta = deltaTK >= 0.0
        ? deltaTK * (1.0 - 0.65 * h)
        : deltaTK * (1.0 + 0.50 * h);
    return max(150.0, curTempK + effDelta);
}

void main() {
    uint N = u_params.dims.x;
    uint x = gl_GlobalInvocationID.x;
    uint z = gl_GlobalInvocationID.y;
    if (x >= N || z >= N) return;

    float dt = clamp(u_params.env.x, 0.001, 0.05);
    float spacing = u_params.env.y;
    float invSpacing = 1.0 / spacing;
    uint idx = z * N + x;

    uint xm = x > 0u ? x - 1u : 0u;
    uint xp = x + 1u < N ? x + 1u : N - 1u;
    uint zm = z > 0u ? z - 1u : 0u;
    uint zp = z + 1u < N ? z + 1u : N - 1u;

    CellData c = src_buf.cells[idx];
    CellData l = src_buf.cells[z * N + xm];
    CellData r = src_buf.cells[z * N + xp];
    CellData d = src_buf.cells[zm * N + x];
    CellData u = src_buf.cells[zp * N + x];

    // 1. Shallow Water Equations (FluidFlux)
    float hL = l.d2.y + l.d0.z;
    float hR = r.d2.y + r.d0.z;
    float hD = d.d2.y + d.d0.z;
    float hU = u.d2.y + u.d0.z;
    float surfC = c.d2.y + c.d0.z;

    const float GRAVITY = 9.81;
    float accelX = (c.d0.z > 0.001 || l.d0.z > 0.001 || r.d0.z > 0.001) ? (-GRAVITY * 0.5 * (hR - hL) * invSpacing) : 0.0;
    float accelZ = (c.d0.z > 0.001 || d.d0.z > 0.001 || u.d0.z > 0.001) ? (-GRAVITY * 0.5 * (hU - hD) * invSpacing) : 0.0;

    float vx = clamp((c.d0.x + accelX * dt) * (1.0 - 2.6 * dt) + u_params.weather.x * 0.35 * dt, -10.0, 10.0);
    float vz = clamp((c.d0.y + accelZ * dt) * (1.0 - 2.6 * dt) + u_params.weather.y * 0.35 * dt, -10.0, 10.0);

    // Courant-clamped shallow water flux so large pools settle smoothly and never explode
    float fluxL = (l.d0.z > 0.0004 && hL > surfC) ? min(l.d0.z * 0.16, (hL - surfC) * 0.10) : 0.0;
    float fluxR = (r.d0.z > 0.0004 && hR > surfC) ? min(r.d0.z * 0.16, (hR - surfC) * 0.10) : 0.0;
    float fluxD = (d.d0.z > 0.0004 && hD > surfC) ? min(d.d0.z * 0.16, (hD - surfC) * 0.10) : 0.0;
    float fluxU = (u.d0.z > 0.0004 && hU > surfC) ? min(u.d0.z * 0.16, (hU - surfC) * 0.10) : 0.0;

    float outSum = 0.0;
    if (c.d0.z > 0.0004) {
        if (surfC > hL) outSum += min(c.d0.z * 0.16, (surfC - hL) * 0.10);
        if (surfC > hR) outSum += min(c.d0.z * 0.16, (surfC - hR) * 0.10);
        if (surfC > hD) outSum += min(c.d0.z * 0.16, (surfC - hD) * 0.10);
        if (surfC > hU) outSum += min(c.d0.z * 0.16, (surfC - hU) * 0.10);
        outSum = min(outSum, c.d0.z * 0.72);
    }

    float waterH = clamp(c.d0.z + (fluxL + fluxR + fluxD + fluxU - outSum) * min(1.0, dt * 16.0), 0.0, 4.0);
    float moisture = c.d1.x;
    float rainRate = u_params.weather.z;
    if (rainRate > 0.0) {
        waterH = clamp(waterH + rainRate * dt, 0.0, 4.0);
        moisture = clamp(moisture + rainRate * 12.0 * dt, 0.0, 1.0);
    }
    moisture = waterH > 0.01 ? clamp(moisture + 0.65 * dt, 0.0, 1.0) : max(0.0, moisture - 0.02 * dt);

    // 2. FluidNinja 2D Advection
    float flowSpeed = sqrt(c.d0.x * c.d0.x + c.d0.y * c.d0.y);
    float tempMean = 0.25 * (l.d0.w + r.d0.w + d.d0.w + u.d0.w);
    float advT = ((c.d0.x >= 0.0 ? (c.d0.w - l.d0.w) : (r.d0.w - c.d0.w)) * c.d0.x)
               + ((c.d0.y >= 0.0 ? (c.d0.w - d.d0.w) : (u.d0.w - c.d0.w)) * c.d0.y);
    float tempK = c.d0.w - advT * invSpacing * 0.20 * dt + (tempMean - c.d0.w) * 1.4 * dt + (293.15 - c.d0.w) * 0.04 * dt;

    float siltIn = ((c.d0.x >= 0.0 ? (c.d1.z - l.d1.z) : (r.d1.z - c.d1.z)) * c.d0.x)
                 + ((c.d0.y >= 0.0 ? (c.d1.z - d.d1.z) : (u.d1.z - c.d1.z)) * c.d0.y);
    float suspSilt = clamp(c.d1.z - siltIn * invSpacing * 0.35 * dt, 0.0, 1.0);
    float looseSed = c.d1.y;
    float deformD = c.d1.w;
    float dust = c.d2.z;
    float rootShield = 1.0 - clamp(c.d2.x, 0.0, 1.0);

    // 3. Rain Silt Erosion vs Grass Root Lock
    float flowSlope = sqrt(accelX * accelX + accelZ * accelZ) * 0.15 + flowSpeed;
    if (waterH > 0.008 && flowSlope > 0.12 && looseSed > 0.02 && rootShield > 0.20) {
        float erode = min(looseSed, 0.35 * flowSlope * rootShield * dt);
        looseSed = max(0.0, looseSed - erode);
        suspSilt = clamp(suspSilt + erode * 1.35, 0.0, 1.0);
    } else if (suspSilt > 0.005 && flowSlope < 0.25) {
        float dep = min(suspSilt, 0.18 * dt);
        suspSilt -= dep;
        looseSed = clamp(looseSed + dep * 0.75, 0.0, 1.0);
    }

    // 4. Apply Dynamic Impulses & First-Principles Ground Contacts (SSBO)
    float cellWX = u_params.env.z + (float(x) + 0.5) * spacing;
    float cellWZ = u_params.env.w + (float(z) + 0.5) * spacing;
    uint impCount = min(u_params.dims.y, 32u);
    for (uint k = 0u; k < impCount; k++) {
        ImpulseData imp = imp_buf.items[k];
        float dxW = cellWX - imp.p0.x;
        float dzW = cellWZ - imp.p0.y;
        float dist = sqrt(dxW * dxW + dzW * dzW);

        if (imp.p1.w < 0.5) {
            // Kind 0: SliderImpulse (spells/blasts)
            float rad = imp.p0.z;
            if (dist <= rad) {
                float falloff = 1.0 - (dist / max(0.01, rad));
                waterH = clamp(waterH + imp.p0.w * falloff, 0.0, 4.0);
                if (imp.p0.w > 0.0) moisture = clamp(moisture + imp.p0.w * 2.5 * falloff, 0.0, 1.0);
                tempK = apply_thermo_impulse(tempK, imp.p1.x * falloff, clamp(moisture + waterH, 0.0, 1.0));
                if (imp.p1.z > 0.0) deformD = clamp(deformD + imp.p1.z * falloff, 0.0, 1.0);
                if (abs(imp.p1.y) > 0.01 && dist > 0.01) {
                    float invD = 1.0 / dist;
                    float boundedSpeed = clamp(imp.p1.y * 0.45, -6.0, 6.0);
                    vx = clamp(vx + (dxW * invD) * boundedSpeed * falloff, -10.0, 10.0);
                    vz = clamp(vz + (dzW * invD) * boundedSpeed * falloff, -10.0, 10.0);
                }
            }
        } else {
            // Kind 1: First-Principles Ground Contact (P = F_n / A vs Soil Bearing Yield)
            float areaM2 = max(0.002, imp.p0.z);
            float rad = max(spacing * 0.75, sqrt(areaM2 / 3.14159265));
            if (dist <= rad) {
                float falloff = 1.0 - (dist / max(0.01, rad));
                float normalN = imp.p0.w;
                float pressureKpa = normalN / (areaM2 * 1000.0);
                float rockResist = looseSed < 0.04 ? 500.0 : 0.0;
                float bearingYieldKpa = 14.0 + (1.0 - moisture) * 10.0 + c.d2.x * 135.0 + rockResist;

                vx = clamp(vx + imp.p1.y * 0.35 * falloff, -14.0, 14.0);
                vz = clamp(vz + imp.p1.z * 0.35 * falloff, -14.0, 14.0);

                if (pressureKpa > bearingYieldKpa && looseSed > 0.04) {
                    float over01 = clamp((pressureKpa - bearingYieldKpa) / 45.0, 0.0, 1.0);
                    deformD = clamp(deformD + 0.14 * over01 * falloff * looseSed, 0.0, 1.0);
                }

                float tangSpeed = sqrt(imp.p1.y * imp.p1.y + imp.p1.z * imp.p1.z);
                float shearWork = pressureKpa * tangSpeed;
                if (shearWork > 6.0 && looseSed > 0.10 && moisture < 0.25 && waterH < 0.02 && c.d2.x < 0.55) {
                    dust = clamp(dust + clamp(shearWork * 0.0022 * falloff * looseSed * rootShield, 0.0, 0.45), 0.0, 1.0);
                }
            }
        }
    }

    // 5. HeatSlider Stacking -> Frost & Steam
    float availMoist = clamp(moisture + waterH * 2.0, 0.0, 1.0);
    float frostInt = c.d3.x;
    float steamInt = c.d2.w;
    if (tempK < 273.15 && availMoist > 0.05) {
        float coldF = clamp((273.15 - tempK) / 38.0, 0.0, 1.0);
        frostInt = clamp(frostInt + coldF * availMoist * 1.4 * dt, 0.0, 1.0);
        steamInt = max(0.0, steamInt - 2.0 * dt);
    } else if (tempK > 373.15 && availMoist > 0.04) {
        float hotF = clamp((tempK - 373.15) / 140.0, 0.0, 1.5);
        float sGen = hotF * availMoist * 1.85 * dt;
        steamInt = clamp(steamInt + sGen, 0.0, 1.0);
        frostInt = max(0.0, frostInt - 3.5 * dt);
        tempK = max(310.0, tempK - sGen * 28.0);
        moisture = max(0.0, moisture - sGen * 0.22);
        waterH = max(0.0, waterH - sGen * 0.06);
    } else {
        frostInt = max(0.0, frostInt - 0.18 * dt);
        steamInt = max(0.0, steamInt - 0.45 * dt);
    }
    tempK = clamp(tempK, 150.0, 1650.0);

    // 6. Wind Dust & Ripple Scour
    if (flowSpeed > 0.35 && looseSed > 0.15 && moisture < 0.28 && waterH < 0.02 && rootShield > 0.35) {
        dust = clamp(dust + clamp((flowSpeed - 0.35) * 0.28 * looseSed * rootShield * dt, 0.0, 0.45), 0.0, 1.0);
        if (flowSpeed > 1.2) deformD = clamp(deformD + 0.05 * looseSed * dt, 0.0, 1.0);
    } else {
        dust = max(0.0, dust - 0.55 * dt);
    }
    if (waterH > 0.04 && flowSpeed > 0.30) {
        deformD = max(0.0, deformD - 0.35 * dt);
    }

    CellData outCell;
    outCell.d0 = vec4(vx, vz, waterH, tempK);
    outCell.d1 = vec4(moisture, looseSed, suspSilt, deformD);
    outCell.d2 = vec4(c.d2.x, c.d2.y, dust, steamInt);
    outCell.d3 = vec4(frostInt, 0.0, 0.0, 0.0);
    dst_buf.cells[idx] = outCell;

    float heatNorm = clamp((tempK - 220.0) / 680.0, 0.0, 1.0);
    out_field.rgba[idx] = packUnorm4x8(vec4(clamp(waterH / 0.55, 0.0, 1.0), suspSilt, deformD, looseSed));
    out_thermal.rgba[idx] = packUnorm4x8(vec4(heatNorm, frostInt, steamInt, dust));
}

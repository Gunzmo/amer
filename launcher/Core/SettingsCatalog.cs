using System;
using System.Collections.Generic;

namespace AmerLauncher.Core
{
    public sealed class SettingDef
    {
        public string Key { get; }
        public string Label { get; }
        public string About { get; }
        public string Category { get; }
        public string[] Choices { get; }

        public SettingDef(string key, string label, string about, string category, string[] choices)
        {
            Key = key;
            Label = label;
            About = about;
            Category = category;
            Choices = choices;
        }
    }

    public static class SettingsCatalog
    {
        private static readonly string[] QUALITY = { "default", "low", "medium", "high", "ultra" };
        private static readonly string[] SWITCH = { "default", "off", "on" };
        private static readonly string[] DIST = { "default", "0.25", "0.5", "0.75", "1", "1.5", "2", "4" };
        private static readonly string[] Z3 = { "default", "0", "1", "2", "3" };

        public static readonly Dictionary<string, string> RenamedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            { "lod_scale", "object_detail_distance" }, { "tex_lod_scale_global", "texture_distance_all" },
            { "tex_lod_scale_mat_high", "texture_distance_high_mat" }, { "tex_lod_scale_mat_med", "texture_distance_medium_mat" },
            { "tex_lod_scale_mat_low", "texture_distance_low_mat" }, { "tex_lod_scale_buildings", "texture_distance_buildings" },
            { "tex_lod_scale_objects", "texture_distance_objects" }, { "tex_lod_scale_hd", "texture_distance_hd_models" },
            { "tex_lod_scale_orphan_hd", "texture_distance_lone_hd" }, { "tex_lod_scale_lod", "texture_distance_distant" },
            { "tex_lod_scale_slod1", "texture_distance_far_1" }, { "tex_lod_scale_slod2", "texture_distance_far_2" },
            { "tex_lod_scale_slod3", "texture_distance_far_3" }, { "tex_lod_scale_slod4", "texture_distance_far_4" },
            { "max_tex_upgrades_per_frame", "texture_upgrades_a_frame" }, { "decoration_resolution_shift", "decoration_texture_shift" },
            { "manual_mip_bias", "texture_level_bias" }, { "ped_max_texture_quality", "people_texture_limit" },
            { "ped_prop_max_texture_quality", "people_props_texture_limit" }, { "vehicle_max_texture_quality", "vehicle_texture_limit" },
            { "weapon_max_texture_quality", "weapon_texture_limit" }
        };

        public static readonly SettingDef[] MainGraphicsDefs =
        {
            new("texture_detail", "Texture Detail", "Lower steps reduce texture VRAM usage.", "Graphics", new[] { "default", "full", "1 level down", "2 levels down" }),
            new("directional_shadow_quality", "Sun Shadows", "Primary sunlight shadow quality.", "Graphics", QUALITY),
            new("shadow_soft_shadows", "Soft Shadows", "Shadow edge softness.", "Graphics", QUALITY),
            new("local_shadow_quality", "Local Shadows", "Shadows from street and interior lights.", "Graphics", QUALITY),
            new("global_illumination_quality", "Global Illumination", "Indirect bounced lighting quality.", "Graphics", QUALITY),
            new("reflection_quality", "Reflections", "Environment and ray-traced reflections.", "Graphics", QUALITY),
            new("volumetrics_quality", "Volumetrics", "Fog, clouds, and light shafts.", "Graphics", QUALITY),
            new("water_quality", "Water Quality", "Ocean and water surface rendering.", "Graphics", QUALITY),
            new("particle_quality", "Particles", "Smoke, sparks, and weather particles.", "Graphics", QUALITY),
            new("object_detail_distance", "Object Detail Distance", "Draw distance for world detail.", "Graphics", DIST),
            new("grass_lod", "Grass Distance", "Draw distance for grass foliage.", "Graphics", DIST),
            new("motion_blur", "Motion Blur", "Camera and movement motion blur.", "Graphics", SWITCH),
            new("exposure", "Exposure (EV)", "Brightness adjustment in stops.", "Graphics", new[] { "default", "-2.0", "-1.5", "-1.0", "-0.75", "-0.5", "-0.25", "0.0", "+0.25", "+0.5", "+0.75", "+1.0", "+1.5", "+2.0" }),
            new("gamma", "Gamma", "Display gamma (default 15).", "Graphics", new[] { "default", "0","1","2","3","4","5","6","7","8","9","10","11","12","13","14","15","16","17","18","19","20","21","22","23","24","25","26","27","28","29","30" }),
            new("first_person", "First-Person View", "Enable first-person mode (or F7 in-game).", "Graphics", SWITCH),
            new("hud_scale", "HUD Scale", "Radar and HUD scale.", "Graphics", new[] { "default", "50%", "75%", "100%", "125%", "150%" }),
            new("hud_placement", "HUD Placement", "Radar placement on ultrawide screens.", "Graphics", new[] { "default", "centered", "screen edges" }),
            new("language", "In-Game Menu Language", "Language for F10 menu and overlay.", "Graphics", new[] { "default", "en", "de", "fr", "pl", "tr", "zh-CN", "zh-TW", "es", "pt-BR", "ru", "it" })
        };

        public static readonly SettingDef[] AdvancedGraphicsDefs =
        {
            new("directional_screen_space_shadow_quality", "Sun Screen-Space Shadows", "Fine contact shadows for sunlight.", "Shadows", Z3),
            new("world_height_shadow_quality", "Height-Map Shadows", "Distant terrain shadow quality.", "Shadows", Z3),
            new("bvh_quality", "Ray-Tracing BVH Quality", "Ray-tracing acceleration structure detail.", "Shadows", QUALITY),
            new("rt_directional_shadows", "Ray-Traced Sun Shadows", "Ray-traced sunlight shadow quality.", "Shadows", QUALITY),
            new("rt_local_shadows", "Ray-Traced Local Shadows", "Ray-traced local light shadows.", "Shadows", QUALITY),
            new("rt_lod_light_shadows", "Ray-Traced Distant Lights", "Shadows for distant LOD lights.", "Shadows", SWITCH),
            new("rt_dynamic_shadows", "Ray-Traced Moving Shadows", "Shadows for moving objects.", "Shadows", SWITCH),
            new("shadow_alpha_shadow_quality", "Foliage Shadow Quality", "Shadows through leaves and fences.", "Shadows", QUALITY),
            new("shadow_alpha_tinted_shadows", "Tinted Transparent Shadows", "Color-tinted shadows through glass.", "Shadows", SWITCH),
            new("shadow_grass_shadows", "Grass Shadows", "Shadows cast by grass.", "Shadows", QUALITY),
            new("shadow_long_shadows", "Long Shadows", "Extended sunset/sunrise shadows.", "Shadows", SWITCH),
            new("shadow_particle_shadows", "Particle Shadows", "Shadows cast by particles.", "Shadows", SWITCH),

            new("lighting_quality", "Lighting Quality", "Overall scene lighting detail.", "Lighting", QUALITY),
            new("mirror_quality", "Mirror Quality", "Mirror reflection resolution.", "Lighting", QUALITY),
            new("ssro_sample_count", "Screen-Space Samples", "SSRO reflection/occlusion samples.", "Lighting", new[] { "default", "1", "2", "4", "8" }),
            new("volumetrics_lighting_quality", "Volumetric Lighting", "Lighting inside fog volumes.", "Lighting", QUALITY),
            new("volumetrics_raymarch_resolution_unclamped", "Volumetric Full Resolution", "Unclamped volumetric raymarching.", "Lighting", SWITCH),
            new("subsurface_scatter_quality", "Subsurface Scattering", "Skin and foliage light scatter.", "Lighting", QUALITY),
            new("alpha_transmission", "Thin Surface Translucency", "Light passing through leaves and cloth.", "Lighting", QUALITY),
            new("lens_flares_screen_res_div_exponent", "Lens Flare Resolution Shift", "Higher values use lighter lens flares.", "Lighting", new[] { "default", "0", "1", "2", "3", "4" }),
            new("timecycle_quality", "Time-of-Day Quality", "Atmospheric timecycle fidelity.", "Lighting", QUALITY),
            new("water_lighting_quality", "Water Lighting", "Lighting and caustics on water.", "Lighting", QUALITY),
            new("water_reflection_ssr", "Water SSR", "Screen-space reflections on water.", "Lighting", SWITCH),
            new("water_reflection_res_x", "Water Reflection Width", "Planar water reflection width.", "Lighting", new[] { "default", "256", "512", "1024", "2048" }),
            new("water_reflection_res_y", "Water Reflection Height", "Planar water reflection height.", "Lighting", new[] { "default", "128", "256", "512", "1024" }),
            new("water_simulation_quality", "Water Simulation", "Fluid physics simulation quality.", "Lighting", QUALITY),
            new("water_surface_wave_sim_quality", "Water Wave Simulation", "Wave surface simulation detail.", "Lighting", QUALITY),
            new("water_tessellation_quality", "Water Tessellation", "Geometric water subdivision.", "Lighting", QUALITY),

            new("tree_quality", "Tree Quality", "Tree geometry and shading detail.", "World", QUALITY),
            new("tree_tessellation_enabled", "Tree Tessellation", "Hardware tessellation on trees.", "World", SWITCH),
            new("imposter_quality", "Imposter Quality", "Distant tree/object stand-ins.", "World", QUALITY),
            new("small_cull_threshold", "Small Object Cull Size", "Skip drawing tiny distant objects.", "World", new[] { "default", "0", "0.5", "1", "2", "4" }),
            new("tessellation", "Terrain Tessellation", "Global surface tessellation.", "World", QUALITY),
            new("deepsurface_quality", "Deep Surface Quality", "Deformable mud, sand, and snow.", "World", QUALITY),
            new("decal_quality", "Decal Quality", "Tire marks and bullet impacts.", "World", QUALITY),
            new("pom_quality", "Parallax Occlusion", "Surface depth illusion quality.", "World", QUALITY),
            new("damage_models_enabled", "Damage Models", "Dynamic vehicle/object deformation.", "World", SWITCH),
            new("hair_simulation_quality", "Hair Simulation", "Strand physics quality.", "World", QUALITY),
            new("hair_gpu_memory_budget", "Hair Memory Budget", "VRAM tier for hair strands.", "World", QUALITY),
            new("fur_display_quality", "Fur Quality", "Fur rendering quality.", "World", QUALITY),
            new("vehicle_lod_bias", "Vehicle Detail Bias", "LOD distance bias for vehicles.", "World", new[] { "default", "-1", "-0.5", "0", "0.5", "1" }),
            new("vehicle_hd_count", "High-Detail Vehicles", "Max simultaneous HD vehicles.", "World", new[] { "default", "0", "1", "2", "3", "4", "6", "8" }),

            new("texture_streaming_quality", "Texture Streaming", "Texture streamer priority.", "Textures", QUALITY),
            new("texture_upgrades_a_frame", "Texture Upgrades / Frame", "Max mip upgrades per frame.", "Textures", new[] { "default", "1", "2", "5", "10", "20", "40" }),
            new("texture_level_bias", "Texture Mip Bias", "Negative = sharper, positive = softer.", "Textures", new[] { "default", "-2", "-1", "-0.5", "0", "0.5", "1" }),
            new("decoration_texture_shift", "Decoration Texture Shift", "Downshift for minor props.", "Textures", Z3),
            new("people_texture_limit", "Character Texture Limit", "Max texture quality for NPCs.", "Textures", QUALITY),
            new("people_props_texture_limit", "Character Props Limit", "Max texture quality for NPC props.", "Textures", QUALITY),
            new("vehicle_texture_limit", "Vehicle Texture Limit", "Max texture quality for vehicles.", "Textures", QUALITY),
            new("weapon_texture_limit", "Weapon Texture Limit", "Max texture quality for weapons.", "Textures", QUALITY),
            new("texture_distance_all", "Texture Distance: All", "Global texture distance scale.", "Textures", DIST),
            new("texture_distance_high_mat", "Texture Distance: High Mat.", "High-detail materials distance.", "Textures", new[] { "default", "0.0625", "0.125", "0.1875", "0.25", "0.375", "0.5", "1" }),
            new("texture_distance_medium_mat", "Texture Distance: Med Mat.", "Medium-detail materials distance.", "Textures", new[] { "default", "0.125", "0.25", "0.375", "0.5", "0.75", "1", "2" }),
            new("texture_distance_low_mat", "Texture Distance: Low Mat.", "Low-detail materials distance.", "Textures", DIST),
            new("texture_distance_buildings", "Texture Distance: Buildings", "Building facade distance.", "Textures", DIST),
            new("texture_distance_objects", "Texture Distance: Objects", "World object distance.", "Textures", DIST),
            new("texture_distance_hd_models", "Texture Distance: HD Models", "Hero HD model distance.", "Textures", DIST),
            new("texture_distance_lone_hd", "Texture Distance: Lone HD", "Standalone HD model distance.", "Textures", DIST),
            new("texture_distance_distant", "Texture Distance: Distant", "Distant LOD distance.", "Textures", new[] { "default", "0.5", "1", "1.5", "2", "3", "4", "8" }),
            new("texture_distance_far_1", "Texture Distance: Far 1", "Super-LOD tier 1 distance.", "Textures", new[] { "default", "1", "2", "3", "4", "6", "8", "16" }),
            new("texture_distance_far_2", "Texture Distance: Far 2", "Super-LOD tier 2 distance.", "Textures", new[] { "default", "2", "4", "6", "8", "12", "16", "32" }),
            new("texture_distance_far_3", "Texture Distance: Far 3", "Super-LOD tier 3 distance.", "Textures", new[] { "default", "4", "8", "12", "16", "24", "32", "64" }),
            new("texture_distance_far_4", "Texture Distance: Far 4", "Super-LOD tier 4 distance.", "Textures", new[] { "default", "8", "16", "24", "32", "48", "64", "128" }),

            new("taa", "Title TAA", "Leave default when using DLSS/FSR.", "Textures", new[] { "default", "0", "1", "2" }),
            new("scaling_mode", "Title Render Scale", "Used only when upscaler is Off.", "Textures", new[] { "default", "1/1", "1/2", "2/3", "3/4", "4/5", "5/6", "7/8", "9/10", "11/12", "14/15", "29/30" }),
            new("motion_blur_limit", "Motion Blur Limit", "Max motion blur length.", "Textures", new[] { "default", "4", "8", "12", "16", "24", "32" }),
            new("motion_blur_scale", "Motion Blur Scale", "Motion blur intensity.", "Textures", new[] { "default", "0.25", "0.5", "0.75", "1", "1.5", "2" }),
            new("nvapi_cvv", "NVAPI CPU-Visible VRAM", "For ReBAR NVIDIA GPUs on older Windows.", "Textures", SWITCH),
            new("sync_interval", "VSync Interval", "Applies only when FPS cap is 0.", "Textures", new[] { "default", "1", "2", "3", "4" }),
            new("async_compute_enabled", "Async Compute", "Title async compute queue.", "Textures", SWITCH),
            new("transfer_queues_enabled", "Transfer Queues", "Title dedicated copy queues.", "Textures", SWITCH),
            new("vrs_enabled", "Variable-Rate Shading", "Title VRS flag.", "Textures", SWITCH),
            new("map_msaa", "Map MSAA", "Pause map anti-aliasing.", "Textures", SWITCH)
        };
    }
}

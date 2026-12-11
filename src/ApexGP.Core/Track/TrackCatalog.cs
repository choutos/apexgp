namespace ApexGP.Core;

/// <summary>Track definitions shipped with the game. All layouts are original.</summary>
public static class TrackCatalog
{
    public static TrackSurface SunriseLoop() => TrackSurface.Build(new TrackData("Sunrise Loop", 16.0,
        (0, 0), (0, -55), (0, -110), (0, -165), (0, -220),
        (15, -244), (60, -268), (112, -276), (170, -262), (222, -224), (244, -172),
        (242, -122), (262, -84), (308, -76),
        (334, -110), (330, -162), (296, -204), (240, -226),
        (180, -218), (142, -188), (144, -148), (124, -114), (88, -104),
        (50, -104), (20, -124), (-14, -118), (-30, -80), (-22, -38), (-24, 6), (-34, 40), (0, 62)));

    public static TrackSurface DolphinRing() => TrackSurface.Build(new TrackData("Dolphin Ring", 16.0,
        (0, 0), (0, -120), (60, -160), (120, -120), (120, 0), (60, 40)));

    /// <summary>Tight, technical hillclimb-style circuit with a hairpin, esses and chicane.</summary>
    public static TrackSurface KanyuPass() => TrackSurface.Build(new TrackData("Kanyu Pass", 13.0,
        (0, -70), (0, -130),
        (48, -170), (105, -185), (152, -162), (172, -116),
        (210, -100), (238, -130), (243, -175), (215, -212),
        (172, -228), (120, -222), (76, -219), (42, -246), (-5, -256), (-52, -246),
        (-95, -222), (-125, -188), (-132, -148),
        (-118, -108), (-95, -78), (-70, -60), (-58, -28),
        (-58, 12), (-40, 52), (-10, 82), (25, 90),
        (58, 62), (54, 22), (34, -6), (16, -24), (0, -44)));

    /// <summary>Fast ring: 280 m straight, wide sweeper, esses and a final chicane.</summary>
    public static TrackSurface BayRing() => TrackSurface.Build(new TrackData("Bay Ring", 17.0,
        (0, 0), (0, -70), (0, -140), (0, -210), (0, -278),
        (44, -318), (106, -338), (172, -340), (234, -322), (286, -286),
        (322, -236), (336, -180), (326, -124), (296, -78), (252, -48),
        (200, -38), (152, -30), (110, -12), (74, 14), (48, 46), (24, 66),
        (0, 72), (-20, 52), (-24, 24), (0, 22)));

    /// <summary>Tight street circuit: 90-degree corners, esses and a narrow lap rhythm.</summary>
    public static TrackSurface HarbourStreet() => TrackSurface.Build(new TrackData("Harbour Street", 12.5,
        (0, 0), (0, -60), (0, -120), (0, -164),
        (36, -196), (90, -206), (140, -192),
        (172, -156), (178, -110), (160, -68),
        (124, -54), (86, -62), (50, -52), (20, -38),
        (-14, -46), (-50, -40), (-80, -16), (-90, 18),
        (-76, 44), (-42, 56), (-8, 50), (14, 34)));

    /// <summary>Flowing GP-style park: long straight, carousel, esses and a wide return.</summary>
    public static TrackSurface MeadowPark() => TrackSurface.Build(new TrackData("Meadow Park", 16.0,
        (0, 0), (0, -80), (0, -160), (0, -228),
        (50, -266), (118, -282), (186, -270),
        (240, -232), (264, -176), (258, -120),
        (236, -72), (194, -50), (148, -52),
        (112, -68), (82, -98), (58, -130),
        (26, -150), (-10, -154), (-44, -140), (-62, -108),
        (-64, -64), (-50, -24), (-24, 24), (-4, 40)));

    public static TrackSurface ByName(string name) => name switch
    {
        "Dolphin Ring" => DolphinRing(),
        "Kanyu Pass" => KanyuPass(),
        "Bay Ring" => BayRing(),
        "Harbour Street" => HarbourStreet(),
        "Meadow Park" => MeadowPark(),
        _ => SunriseLoop(),
    };
}

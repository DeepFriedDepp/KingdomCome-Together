// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
// WO-228 Phase 4 (docs/WO-228-findings.md): the conversation camera's measure -- the probe's rows as the DLL sends them (op 94 cmd 10)
// and as the log keeps them.
using System.Buffers.Binary;
using KcdMp.Client;
using Xunit;

namespace KcdMp.Client.Tests;

public class Wo228CamTests
{
    private static byte[] Row(long t, byte role, byte flags, params float[] f)
    {
        var b = new byte[Wo228Rules.CamRowBytes];
        BinaryPrimitives.WriteInt64LittleEndian(b, t);
        b[8] = role; b[9] = flags;
        for (int i = 0; i < 12; i++) BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(10 + 4 * i), f[i]);
        return b;
    }

    [Fact]
    public void TheProbesRowsAreReadAsTheDllWritesThem()
    {
        Assert.Equal(58, Wo228Rules.CamRowBytes);   // wo203_cam.cpp kProbeRowBytes: t 8, role 1, flags 1, twelve floats
        byte[] a = Row(123456789012, 1, 3, 1.5f, 2.5f, 3.5f, 0.1f, 0.2f, 0.3f, 0.9f, 0.6109f, 10f, 20f, 30f, 1.57f);
        byte[] b = Row(123456789062, 2, 0, 4f, 5f, 6f, 0f, 0f, 0f, 1f, 0.7f, 0f, 0f, 0f, 0f);
        var rows = Wo228Rules.ParseCamRows([2, .. a, .. b]);
        Assert.Equal(2, rows.Count);
        Assert.Equal(123456789012, rows[0].T);
        Assert.Equal((byte)1, rows[0].Role);
        Assert.Equal((byte)3, rows[0].Flags);
        Assert.Equal(2.5f, rows[0].Y);
        Assert.Equal(0.9f, rows[0].Qw);
        Assert.Equal(0.6109f, rows[0].Fov);
        Assert.Equal(30f, rows[0].Az);
        Assert.Equal(1.57f, rows[0].Yaw);
        Assert.Equal((byte)2, rows[1].Role);
        Assert.Equal(6f, rows[1].Z);
        // a reply of the wrong length is no rows (never a guess)
        Assert.Empty(Wo228Rules.ParseCamRows([2, .. a]));
        Assert.Empty(Wo228Rules.ParseCamRows([]));
        Assert.Empty(Wo228Rules.ParseCamRows([0]));
    }

    [Fact]
    public void ARowsLineSaysWhoseScreenItIsAndIsOneFormat()
    {
        var rows = Wo228Rules.ParseCamRows([1, .. Row(1000, 2, 1, 1f, 2f, 3f, 0f, 0f, 0.70711f, 0.70711f, 0.6f, 4f, 5f, 6f, 0.5f)]);
        string line = Wo228Rules.CamLine(rows[0], "0:17");
        Assert.Equal("W228-CAM r=L cid=0:17 t=1000 f=1 p=1.000,2.000,3.000 q=0.00000,0.00000,0.70711,0.70711 fov=0.6000 a=4.000,5.000,6.000 yaw=0.5000", line);
        Assert.StartsWith("W228-CAM r=S ", Wo228Rules.CamLine(rows[0] with { Role = 1 }, "1:3"));
    }
}

// Copyright (C) 2026 the Kingdom Come: Together contributors (AUTHORS). SPDX-License-Identifier: GPL-3.0-only
// GPLv3 section 7 additional terms: NOTICE. This project's own code only; Kingdom Come: Deliverance II and its
// content belong to Warhorse Studios and PLAION. Unofficial, free, not affiliated with or endorsed by them.
using KcdMp.Wire;
using Xunit;

namespace KcdMp.Client.Tests;

public class W232ClinchIdleTests
{
    [Fact] public void No_clinch_never_ends() => Assert.False(W232DuelRules.ClinchIdle(0, 0, 100_000));
    [Fact] public void Idle_since_start_ends_after_four_seconds() => Assert.True(W232DuelRules.ClinchIdle(1000, 0, 5001));
    [Fact] public void Exactly_four_seconds_holds() => Assert.False(W232DuelRules.ClinchIdle(1000, 0, 5000));
    [Fact] public void A_late_action_moves_the_clock() { Assert.False(W232DuelRules.ClinchIdle(1000, 4000, 7999)); Assert.True(W232DuelRules.ClinchIdle(1000, 4000, 8001)); }
    [Fact] public void An_action_before_the_start_is_ignored() => Assert.True(W232DuelRules.ClinchIdle(5000, 100, 9001));
    [Fact] public void Switch_off_never_ends() => Assert.False(W232DuelRules.ClinchIdle(1000, 0, 100_000, on: false));
    [Fact] public void Own_limit_is_used() => Assert.True(W232DuelRules.ClinchIdle(1000, 0, 2500, 1000));
}

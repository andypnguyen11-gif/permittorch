using Microsoft.Extensions.Configuration;
using PermitTorch.Api.Data;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Infrastructure.RoofLeads;
using static PermitTorch.Api.Tests.Features.RoofLeads.RoofTestData;

namespace PermitTorch.Api.Tests.Features.RoofLeads;

public class RoofRowTests
{
    [Fact]
    public void Every_saved_fixture_row_parses_and_unknown_fields_are_ignored()
    {
        var rows = FixtureRows().Select(r => RoofRow.From(r, Now, out _)).ToList();

        Assert.All(rows, Assert.NotNull);
        var houston = rows.Single(r => r!.Source == RoofSource.HoustonSoldPermits)!;
        Assert.Equal("2529 RUSK ST|77003", houston.AddressKey);
        Assert.Equal(RoofEventKind.EntireReroof, houston.Kind);
        Assert.Equal(new DateOnly(2026, 12, 17), houston.EventDate);
        Assert.Equal("APOLLO ROOFING", houston.Contractor);
        Assert.Null(houston.County);
        Assert.Equal(RoofEventKind.Checked, rows.Single(r => r!.AddressKey.StartsWith("1113"))!.Kind);
    }

    [Fact]
    public void A_row_without_address_key_is_refused_so_homes_are_never_keyed_in_csharp()
    {
        Assert.Null(RoofRow.From(Row("1 A ST|77550") with { AddressKey = null }, Now, out var problem));
        Assert.Contains("address_key", problem);
    }

    [Theory]
    [InlineData("roof_event", "replaced_gutter")]
    [InlineData("source", "zillow")]
    [InlineData("date", "2026-13-01")]
    [InlineData("date", "2030-01-01")]
    [InlineData("zip", "7755")]
    public void An_invalid_row_is_refused(string field, string value)
    {
        var row = Row("1 A ST|77550");
        row = field switch
        {
            "roof_event" => row with { RoofEvent = value },
            "source" => row with { Source = value },
            "date" => row with { RoofEventDate = value },
            _ => row with { Zip = value },
        };
        Assert.Null(RoofRow.From(row, Now, out _));
    }

    [Theory]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("ftp://example.com/x", null)]
    [InlineData("https://example.com/permit/1", "https://example.com/permit/1")]
    public void Only_an_http_record_link_is_kept(string url, string? kept) =>
        Assert.Equal(kept, RoofRow.From(Row("1 A ST|77550", recordUrl: url), Now, out _)!.RecordUrl);

    [Fact]
    public void A_zero_valuation_means_unknown() =>
        Assert.Null(RoofRow.From(Row("1 A ST|77550") with { Valuation = 0 }, Now, out _)!.Valuation);
}

public class RoofAddressKeyTests
{
    [Theory]
    [InlineData("2505 AVE O|77550", "AVE O")]
    [InlineData("2516 1/2 AVE O|77550", "AVE O")]
    [InlineData("1113 11TH ST REAR|77550", "11TH ST")]
    [InlineData("10 MAIN ST APT 4B|77002", "MAIN ST")]
    [InlineData("12A-14 BAY DR|77550", "BAY DR")]
    [InlineData("AVE O|77550", null)]
    public void The_street_is_the_key_without_house_number_or_unit(string key, string? street) =>
        Assert.Equal(street, RoofAddressKey.Street(key));
}

public class RoofMergeTests
{
    [Fact]
    public void The_newest_age_resetting_event_dates_the_roof()
    {
        var home = Home(Event(RoofEventKind.YearBuilt, "1938-01-01", RoofSource.Hcad),
            Event(RoofEventKind.EntireReroof, "2010-02-22", recordId: "608877"));
        RoofMerge.Apply(home);

        Assert.Equal(RoofEventKind.EntireReroof, home.RoofEvent);
        Assert.Equal(new DateOnly(2010, 2, 22), home.RoofDate);
        Assert.Equal(RoofConfidence.High, home.Confidence);
        Assert.Equal("Re-roof certificate 2010-02-22 (TDI windstorm 608877)", RoofLabels.Evidence(home));
    }

    [Fact]
    public void On_the_same_day_entire_reroof_beats_new_build_beats_year_built()
    {
        var home = Home(Event(RoofEventKind.YearBuilt, "2005-01-01", RoofSource.Hcad),
            Event(RoofEventKind.NewBuild, "2005-01-01"));
        RoofMerge.Apply(home);
        Assert.Equal(RoofEventKind.NewBuild, home.RoofEvent);
        Assert.Equal(RoofConfidence.Medium, home.Confidence);

        home.Events.Add(Event(RoofEventKind.EntireReroof, "2005-01-01", RoofSource.HcadPermits));
        RoofMerge.Apply(home);
        Assert.Equal(RoofEventKind.EntireReroof, home.RoofEvent);
    }

    [Fact]
    public void A_partial_reroof_never_resets_roof_age()
    {
        var home = Home(Event(RoofEventKind.YearBuilt, "1980-01-01", RoofSource.Hcad),
            Event(RoofEventKind.PartialReroof, "2020-06-01"));
        RoofMerge.Apply(home);

        Assert.Equal(new DateOnly(1980, 1, 1), home.RoofDate);
        Assert.Equal(new DateOnly(2020, 6, 1), home.PartialReroofDate);
        Assert.Equal("Year built 1980, no later roofing record (HCAD); newer partial re-roof 2020-06-01", RoofLabels.Evidence(home));
    }

    [Fact]
    public void A_home_with_only_partial_reroofs_has_no_known_roof_age()
    {
        var home = Home(Event(RoofEventKind.PartialReroof, "2004-08-15"));
        RoofMerge.Apply(home);

        Assert.Null(home.RoofDate);
        Assert.Null(home.Confidence);
        Assert.Equal(new DateOnly(2004, 8, 15), home.PartialReroofDate);
        Assert.Equal(new DateOnly(2004, 8, 15), home.LatestWorkOn);
    }

    [Fact]
    public void Year_built_is_medium_where_roofing_is_recorded_and_low_elsewhere()
    {
        var recorded = Home(Event(RoofEventKind.YearBuilt, "1990-01-01", RoofSource.Hcad, recordsArea: true));
        var unrecorded = Home(Event(RoofEventKind.YearBuilt, "1990-01-01", RoofSource.Hcad, recordsArea: false));
        RoofMerge.Apply(recorded);
        RoofMerge.Apply(unrecorded);

        Assert.Equal(RoofConfidence.Medium, recorded.Confidence);
        Assert.Equal(RoofConfidence.Low, unrecorded.Confidence);
    }

    [Fact]
    public void A_checked_row_records_when_the_home_was_last_looked_up_and_dates_nothing()
    {
        var home = Home(Event(RoofEventKind.Checked, "2026-09-01"), Event(RoofEventKind.Checked, "2026-12-19"));
        RoofMerge.Apply(home);

        Assert.Null(home.RoofDate);
        Assert.Equal(new DateOnly(2026, 12, 19), home.LastCheckedOn);
        Assert.Equal("No roofing record found, last checked 2026-12-19", RoofLabels.Evidence(home));
    }

    [Fact]
    public void Roof_age_counts_whole_years_from_the_roof_date()
    {
        Assert.Equal(16, RoofLabels.Age(new DateOnly(2010, 2, 22), Today));
        Assert.Equal(18, RoofLabels.Age(new DateOnly(2007, 12, 20), Today));
        Assert.Equal(19, RoofLabels.Age(new DateOnly(2007, 12, 19), Today));
        Assert.Equal(20, RoofLabels.Age(new DateOnly(2006, 12, 19), Today));
        Assert.Null(RoofLabels.Age(null, Today));
    }
}

public class RoofLeadScoringEngineTests
{
    private static readonly RoofLeadScoringEngine Engine = new(new RoofLeadScoringOptions());

    private static RoofScore Score(RoofProperty home, int neighbours = 0)
    {
        RoofMerge.Apply(home);
        return Engine.Score(home, Today, neighbours);
    }

    private static List<string> Types(RoofScore s) => s.Signals.Select(x => x.SignalType).ToList();

    [Fact]
    public void A_documented_roof_twenty_years_old_scores_highest_and_every_point_is_a_signal()
    {
        var score = Score(Home(Event(RoofEventKind.EntireReroof, "2006-05-05", RoofSource.HcadPermits)));

        Assert.Equal([RoofSignals.Base, RoofSignals.RoofAge20Plus, RoofSignals.DocumentedDate], Types(score));
        Assert.Equal(75, score.Score);
        Assert.Equal(score.Score, score.Signals.Sum(s => s.Weight));
        Assert.Contains("20 years old", score.Signals[1].Description);
    }

    [Fact]
    public void A_documented_roof_beats_year_built_of_the_same_age()
    {
        var documented = Score(Home(Event(RoofEventKind.EntireReroof, "2004-01-01")));
        var yearBuilt = Score(Home(Event(RoofEventKind.YearBuilt, "2004-01-01", RoofSource.Hcad)));
        Assert.True(documented.Score > yearBuilt.Score);
        Assert.Contains(RoofSignals.YearBuiltOnly, Types(yearBuilt));
    }

    [Fact]
    public void An_entire_reroof_in_the_last_ten_years_pushes_the_home_down()
    {
        var score = Score(Home(Event(RoofEventKind.YearBuilt, "1950-01-01", RoofSource.Hcad),
            Event(RoofEventKind.EntireReroof, "2021-03-01", RoofSource.HoustonSoldPermits)));
        Assert.Contains(RoofSignals.RecentEntireReroof, Types(score));
        Assert.Equal(0, score.Score);
    }

    [Fact]
    public void Year_built_where_roofing_leaves_no_record_is_marked_down()
    {
        var score = Score(Home(Event(RoofEventKind.YearBuilt, "1975-01-01", RoofSource.Hcad, recordsArea: false)));
        Assert.Contains(RoofSignals.NoRecordsArea, Types(score));
        Assert.Equal(20 + 40 + 5 - 15, score.Score);
    }

    [Fact]
    public void A_fresh_re_roof_on_the_same_street_raises_the_score()
    {
        var alone = Score(Home(Event(RoofEventKind.YearBuilt, "1985-01-01", RoofSource.Hcad)));
        var withNeighbours = Score(Home(Event(RoofEventKind.YearBuilt, "1985-01-01", RoofSource.Hcad)), neighbours: 2);
        Assert.Equal(15, withNeighbours.Score - alone.Score);
        Assert.Contains("2 neighbours on TEST ST", withNeighbours.Signals.Single(s => s.SignalType == RoofSignals.NeighborReroof).Description);
    }

    [Fact]
    public void A_roof_15_to_19_years_old_gets_the_smaller_age_signal()
    {
        var score = Score(Home(Event(RoofEventKind.EntireReroof, "2010-02-22")));
        Assert.Contains(RoofSignals.RoofAge15To19, Types(score));
        Assert.DoesNotContain(RoofSignals.RoofAge20Plus, Types(score));
    }

    [Fact]
    public void Weights_come_from_configuration()
    {
        var options = new RoofLeadScoringOptions();
        options.Weights[RoofSignals.RoofAge20Plus] = 10;
        var home = Home(Event(RoofEventKind.EntireReroof, "2000-01-01"));
        RoofMerge.Apply(home);
        Assert.Equal(45, new RoofLeadScoringEngine(options).Score(home, Today, 0).Score);
    }
}

public class RoofLeadConfigTests
{
    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Theory]
    [InlineData("GALVESTON", "GALVESTON", "galveston-tx")]
    [InlineData("HARRIS", "LA PORTE", "houston-tx")]
    [InlineData(null, "HOUSTON", "houston-tx")]
    [InlineData(null, "houston", "houston-tx")]
    [InlineData("BRAZORIA", "PEARLAND", null)]
    [InlineData(null, null, null)]
    public void A_row_belongs_to_the_market_of_its_county_else_its_city(string? county, string? city, string? market) =>
        Assert.Equal(market, RoofLeadMarkets.Resolve(RoofLeadMarkets.Defaults, county, city));

    [Fact]
    public void Markets_are_configuration()
    {
        var markets = RoofLeadMarkets.From(Config(new()
        {
            ["RoofLeads:Markets:0:Slug"] = "Pearland-TX", ["RoofLeads:Markets:0:Name"] = "Pearland",
            ["RoofLeads:Markets:0:Counties:0"] = "brazoria",
        }));
        Assert.Equal("pearland-tx", Assert.Single(markets).Slug);
        Assert.Equal("pearland-tx", RoofLeadMarkets.Resolve(markets, "Brazoria", null));
    }

    [Fact]
    public void An_empty_task_setting_turns_that_source_off()
    {
        var tasks = RoofLeadTasks.From(Config(new()
        {
            [RoofLeadTasks.TdiSetting] = " tdi ", [RoofLeadTasks.HoustonSetting] = "", [RoofLeadTasks.HcadSetting] = "hcad",
        }));
        Assert.Equal(["tdi", "hcad"], tasks);
    }

    [Theory]
    [InlineData(UserRole.Member, false, "", false)]
    [InlineData(UserRole.Member, true, "", true)]
    [InlineData(UserRole.SuperAdmin, false, "", true)]
    [InlineData(UserRole.Member, false, "x@y.com, roofer@example.com", true)]
    public void Roof_leads_are_open_to_staff_the_free_pilot_and_listed_accounts(UserRole role, bool free, string allowed, bool expected)
    {
        var user = new AppUser { Email = "Roofer@Example.com", Role = role };
        Assert.Equal(expected, RoofLeadAccess.IsAllowed(user, free, Config(new() { ["RoofLeads:AllowedEmails"] = allowed })));
    }
}

public class ApifyRoofLeadSourceTests
{
    // A TDI run that hits its timeout has already marked its addresses checked, so its rows must
    // still be read or they are lost until the addresses go stale.
    [Theory]
    [InlineData("SUCCEEDED", true)]
    [InlineData("TIMED-OUT", true)]
    [InlineData("timed-out", true)]
    [InlineData("ABORTED", true)]
    [InlineData("RUNNING", false)]
    [InlineData("READY", false)]
    [InlineData("FAILED", false)]
    [InlineData(null, false)]
    public void A_finished_run_is_read_even_when_it_timed_out_or_was_aborted(string? status, bool readable) =>
        Assert.Equal(readable, ApifyRoofLeadSource.IsReadable(status));
}

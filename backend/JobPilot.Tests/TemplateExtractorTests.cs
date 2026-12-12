using JobPilot.Application.Discovery.Templates;
using Xunit;

namespace JobPilot.Tests;

/// <summary>
/// Tests for the generic, template-driven extraction engine and the hosted JSON templates.
/// All inputs are offline: either sanitized fixtures committed under Fixtures/Templates, the
/// user-saved offline probe samples when they are present in the working tree, or clearly labelled
/// synthetic strings. No test performs a network call.
/// </summary>
public sealed class TemplateExtractorTests
{
    private static readonly IReadOnlyDictionary<string, SourceTemplate> Templates =
        TemplateCatalog.LoadFromDirectory(TemplatesDirectory());

    [Fact]
    public void CatalogLoadsVersionedTemplatesAndMarksUnverifiedDetail()
    {
        Assert.True(Templates.Count >= 4);
        Assert.Contains("jobstreet.list.v1", Templates.Keys);
        Assert.Contains("indeed.list.v1", Templates.Keys);
        Assert.Contains("jobstreet.deepseek.v1", Templates.Keys);
        Assert.Contains("myfuturejobs.list.v1", Templates.Keys);

        var jobStreet = Templates["jobstreet.list.v1"];
        Assert.Equal("jobstreet", jobStreet.SourceCode);
        Assert.Equal(1, jobStreet.TemplateVersion);
        Assert.Equal(SourceTemplateDocumentTypes.Html, jobStreet.DocumentType);
        Assert.Contains(jobStreet.EmbeddedStates, state =>
            state.Kind == EmbeddedStateKinds.JsAssignment && state.Marker == "window.SEEK_REDUX_DATA = ");
        Assert.NotNull(jobStreet.Listing);
        Assert.Equal(CardStrategies.JsonArray, jobStreet.Listing!.CardsStrategy);
        Assert.Equal("SEEK_REDUX", jobStreet.Listing.CardsState);
        Assert.Equal("$.results.results.jobs", jobStreet.Listing.CardsJsonPath);
        Assert.Equal("https://my.jobstreet.com/job/{externalId}", jobStreet.Listing.UrlTemplate);
        Assert.Equal(new[] { "title", "externalId", "url" }, jobStreet.Listing.RequiredFields);
        Assert.Contains("h3 a[data-automation=jobTitle]", jobStreet.Listing.Fields["title"].Select(field => field.Selector));
        Assert.True(jobStreet.Detail is { Verified: false });

        var indeed = Templates["indeed.list.v1"];
        Assert.Equal(CardStrategies.Css, indeed.Listing!.CardsStrategy);
        Assert.Equal("div.job_seen_beacon", indeed.Listing.CardSelector);
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk={externalId}", indeed.Listing.UrlTemplate);
        Assert.True(indeed.Detail is { Verified: false });

        var markdown = Templates["jobstreet.deepseek.v1"];
        Assert.Equal(SourceTemplateDocumentTypes.Markdown, markdown.DocumentType);
        Assert.NotEmpty(markdown.VerifiedAgainstSamples);
        Assert.Null(markdown.Listing);
        Assert.True(markdown.Detail is { Verified: false });
        Assert.Contains("partially verified", markdown.Notes, StringComparison.OrdinalIgnoreCase);

        var myFutureJobs = Templates["myfuturejobs.list.v1"];
        Assert.Equal(CardStrategies.Css, myFutureJobs.Listing!.CardsStrategy);
        Assert.Null(myFutureJobs.Detail);
    }

    [Fact]
    public void JobStreetSanitizedFixtureExtractsSixListings()
    {
        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);

        var listings = extractor.ExtractListings(ReadFixture("jobstreet-list.sanitized.html"));

        Assert.Equal(6, listings.Count);
        var first = listings[0];
        Assert.Equal("ADMIN ASSISTANT, WARD ADMINISTRATION", first.Get("title"));
        Assert.Equal("KPJ Healthcare", first.Get("companyName"));
        Assert.Equal("Kuala Lumpur City Centre, Kuala Lumpur", first.Get("location"));
        Assert.Equal("96431288", first.Get("externalId"));
        Assert.Equal("https://my.jobstreet.com/job/96431288", first.Url);
        Assert.Equal("1d ago", first.Get("postedText"));
        Assert.Equal("Administration & Office Support", first.Get("category"));
        Assert.Equal("Full time", first.Get("employmentType"));
        Assert.Equal("2026-12-11T06:00:00.000Z", first.Get("postedAt"));
        Assert.StartsWith("Assist in weekend/PH Admin Assistant duty roster assignment.", first.Get("description")!);
        Assert.Null(first.Get("salaryText"));

        var second = listings[1];
        Assert.Equal("Admin & Operations Assistant (Front Desk)", second.Get("title"));
        Assert.Equal("Internec Business Sdn Bhd", second.Get("companyName"));
        Assert.Equal("https://my.jobstreet.com/job/96435141", second.Url);
        Assert.NotNull(second.Get("salaryText"));

        var health = extractor.LastListingHealth;
        Assert.True(health.IsHealthy);
        Assert.Equal(6, health.RecordsExtracted);
        Assert.Equal(1.0, health.RequiredFieldSuccessRate, 3);
        Assert.Empty(health.MissingFieldNames);
        Assert.Equal(6, health.RequiredFieldHits["title"]);
        Assert.Equal(6, health.RequiredFieldHits["externalId"]);
        Assert.Equal(6, health.RequiredFieldHits["url"]);
    }

    [Fact]
    public void JobStreetSavedSampleExtractsThirtyListings()
    {
        var samplePath = Path.Combine(RepoRoot(), "probe-samples", "jobstreet",
            "Software Developer Jobs (with Salaries) - Dec 2026 _ Jobstreet.html");
        if (!File.Exists(samplePath)) return; // Raw user samples are optional offline evidence.

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);

        var listings = extractor.ExtractListings(File.ReadAllText(samplePath));

        Assert.Equal(30, listings.Count);
        Assert.Equal("ADMIN ASSISTANT, WARD ADMINISTRATION", listings[0].Get("title"));
        Assert.Equal("KPJ Healthcare", listings[0].Get("companyName"));
        Assert.Equal("Kuala Lumpur City Centre, Kuala Lumpur", listings[0].Get("location"));
        Assert.Equal("96431288", listings[0].Get("externalId"));
        Assert.Equal("https://my.jobstreet.com/job/96431288", listings[0].Url);
        Assert.True(extractor.LastListingHealth.IsHealthy);
    }

    [Fact]
    public void JobStreetFallsBackToHtmlCardsWhenEmbeddedStateShapeChanges()
    {
        var fixture = ReadFixture("jobstreet-list.sanitized.html");
        var mutated = fixture.Replace("\"jobs\":", "\"jobCards\":", StringComparison.Ordinal);
        Assert.NotEqual(fixture, mutated);

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);
        var listings = extractor.ExtractListings(mutated);

        Assert.Equal(6, listings.Count);
        Assert.Equal("ADMIN ASSISTANT, WARD ADMINISTRATION", listings[0].Get("title"));
        Assert.Equal("KPJ Healthcare", listings[0].Get("companyName"));
        Assert.Equal("Kuala Lumpur City Centre, Kuala Lumpur", listings[0].Get("location"));
        Assert.Equal("https://my.jobstreet.com/job/96431288", listings[0].Url);
        Assert.Equal("1d ago", listings[0].Get("postedText"));
        Assert.True(extractor.LastListingHealth.IsHealthy);
    }

    [Fact]
    public void MissingRequiredFieldInOneCardIsReportedInHealth()
    {
        var fixture = ReadFixture("jobstreet-list.sanitized.html");
        var mutated = fixture.Replace(
            "\"title\": \"ADMIN ASSISTANT, WARD ADMINISTRATION\",",
            "\"jobTitle\": \"ADMIN ASSISTANT, WARD ADMINISTRATION\",",
            StringComparison.Ordinal);
        Assert.NotEqual(fixture, mutated);

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);
        var listings = extractor.ExtractListings(mutated);

        Assert.Equal(6, listings.Count);
        Assert.Null(listings[0].Get("title"));
        Assert.Equal("Admin & Operations Assistant (Front Desk)", listings[1].Get("title"));

        var health = extractor.LastListingHealth;
        Assert.False(health.IsHealthy);
        Assert.Contains("title", health.MissingFieldNames);
        Assert.Equal(5, health.RequiredFieldHits["title"]);
        Assert.Equal(6, health.RequiredFieldTotals["title"]);
        Assert.Equal(6, health.RequiredFieldHits["externalId"]);
        Assert.Equal(6, health.RequiredFieldTotals["externalId"]);
        Assert.True(health.RequiredFieldSuccessRate < 1.0);
    }

    [Fact]
    public void IndeedSanitizedFixtureExtractsSixListings()
    {
        var extractor = new TemplateDrivenExtractor(Templates["indeed.list.v1"]);

        var listings = extractor.ExtractListings(ReadFixture("indeed-list.sanitized.html"));

        Assert.Equal(6, listings.Count);
        var first = listings[0];
        Assert.Equal("Junior AI Software Developer", first.Get("title"));
        Assert.Equal("Jotex Sdn. Bhd.", first.Get("companyName"));
        Assert.Equal("Kuala Lumpur", first.Get("location"));
        Assert.Equal("RM 2,000 - RM 3,500 a month", first.Get("salaryText"));
        Assert.Equal("7b06c65c643c64f8", first.Get("externalId"));
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=7b06c65c643c64f8", first.Url);

        var second = listings[1];
        Assert.Equal("Senior Software Developer", second.Get("title"));
        Assert.Equal("Cash Bridge", second.Get("companyName"));
        Assert.Equal("Remote in Kuala Lumpur", second.Get("location"));
        Assert.Equal("https://malaysia.indeed.com/viewjob?jk=a7266b5075afb143", second.Url);

        var health = extractor.LastListingHealth;
        Assert.True(health.IsHealthy);
        Assert.Equal(6, health.RecordsExtracted);
        Assert.Equal(6, health.RequiredFieldHits["title"]);
        Assert.Equal(6, health.RequiredFieldHits["externalId"]);
        Assert.Equal(6, health.RequiredFieldHits["url"]);
    }

    [Fact]
    public void IndeedSavedSampleExtractsServerRenderedCards()
    {
        var samplePath = Path.Combine(RepoRoot(), "probe-samples", "indeed",
            "1,000+ Software Developer Jobs, Employment 12 December 2026_ Indeed.html");
        if (!File.Exists(samplePath)) return; // Raw user samples are optional offline evidence.

        var extractor = new TemplateDrivenExtractor(Templates["indeed.list.v1"]);

        var listings = extractor.ExtractListings(File.ReadAllText(samplePath));

        Assert.Equal(16, listings.Count);
        Assert.Equal("Junior AI Software Developer", listings[0].Get("title"));
        Assert.Equal("Jotex Sdn. Bhd.", listings[0].Get("companyName"));
        Assert.Equal("7b06c65c643c64f8", listings[0].Get("externalId"));
        Assert.True(extractor.LastListingHealth.IsHealthy);
    }

    [Fact]
    public void HtmlStructureChangeReturnsNoCardsWithoutThrowing()
    {
        var fixture = ReadFixture("indeed-list.sanitized.html");
        var mutated = fixture.Replace("class=\"job_seen_beacon\"", "class=\"job_seen_beacon--renamed\"", StringComparison.Ordinal);
        Assert.NotEqual(fixture, mutated);

        var extractor = new TemplateDrivenExtractor(Templates["indeed.list.v1"]);
        var listings = extractor.ExtractListings(mutated);

        Assert.Empty(listings);
        var health = extractor.LastListingHealth;
        Assert.False(health.IsHealthy);
        Assert.Equal(0, health.RecordsExtracted);
        Assert.Contains("title", health.MissingFieldNames);
        Assert.Equal(0.0, health.RequiredFieldSuccessRate, 3);
    }

    [Fact]
    public void JsonLdDetailExtractionUsesSyntheticJobPosting()
    {
        // Clearly synthetic: invented company, title, and description. No real JobStreet detail page was captured.
        const string syntheticHtml = """
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <title>Synthetic JSON-LD detail fixture</title>
            <script type="application/ld+json">
            {
              "@context": "https://schema.org",
              "@type": "JobPosting",
              "title": "Synthetic Senior Software Engineer (synthetic fixture)",
              "hiringOrganization": { "@type": "Organization", "name": "Synthetic Example Sdn. Bhd." },
              "jobLocation": [
                { "@type": "Place", "address": { "@type": "PostalAddress", "addressLocality": "Kuala Lumpur" } }
              ],
              "datePosted": "2026-12-01",
              "description": "<p>Synthetic description used only by the template extractor unit test.</p>"
            }
            </script>
            </head>
            <body>
            <h1 data-automation="job-detail-title">Synthetic CSS title fallback</h1>
            <div data-automation="jobAdDetails"><p>Synthetic CSS description fallback.</p></div>
            </body>
            </html>
            """;

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);
        var document = extractor.ExtractDetail(syntheticHtml);

        Assert.NotNull(document);
        Assert.Equal("Synthetic Senior Software Engineer (synthetic fixture)", document!.Get("title"));
        Assert.Equal("Synthetic Example Sdn. Bhd.", document.Get("companyName"));
        Assert.Equal("Kuala Lumpur", document.Get("location"));
        Assert.Equal("2026-12-01", document.Get("postedAt"));
        Assert.Contains("Synthetic description used only by the template extractor unit test.", document.Get("description")!);
        Assert.Null(document.Url);

        var health = extractor.LastDetailHealth;
        Assert.NotNull(health);
        Assert.True(health!.IsHealthy);
        Assert.Equal(1, health.RecordsExtracted);
    }

    [Fact]
    public void JsonLdDetailExtractionFallsBackToCssWhenJsonLdIsAbsent()
    {
        const string syntheticHtml = """
            <!DOCTYPE html>
            <html lang="en">
            <body>
            <h1 data-automation="job-detail-title">Synthetic CSS-only title</h1>
            <div data-automation="jobAdDetails">Synthetic CSS-only description body.</div>
            </body>
            </html>
            """;

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.list.v1"]);
        var document = extractor.ExtractDetail(syntheticHtml);

        Assert.NotNull(document);
        Assert.Equal("Synthetic CSS-only title", document!.Get("title"));
        Assert.Equal("Synthetic CSS-only description body.", document.Get("description"));
        Assert.Null(document.Get("companyName"));
    }

    [Fact]
    public void MarkdownDetailExtractionUsesClearlyLabelledSyntheticMarkdown()
    {
        // Clearly synthetic: invented Markdown, because DeepSeek Fetch to JobStreet is blocked at the
        // target, so no real captured JobStreet Markdown exists in the repository.
        const string syntheticMarkdown = """
            # Synthetic Senior Software Engineer (synthetic Markdown fixture)

            Synthetic fixture for the markdown template test. DeepSeek Fetch to JobStreet is blocked
            at the target, so this text is invented and is not a real JobStreet posting.

            Location: Kuala Lumpur, Malaysia
            Salary: RM 8,000 - RM 10,000 per month
            Employment Type: Full-time

            ## Synthetic description

            This invented body exists only so the description regex has content to return.
            """;

        var extractor = new TemplateDrivenExtractor(Templates["jobstreet.deepseek.v1"]);
        var document = extractor.ExtractDetail(syntheticMarkdown);

        Assert.NotNull(document);
        Assert.Equal("Synthetic Senior Software Engineer (synthetic Markdown fixture)", document!.Get("title"));
        Assert.Equal("Kuala Lumpur, Malaysia", document.Get("location"));
        Assert.Equal("RM 8,000 - RM 10,000 per month", document.Get("salaryText"));
        Assert.Equal("Full-time", document.Get("employmentType"));
        Assert.Equal(syntheticMarkdown.Trim(), document.Get("description"));
        Assert.Null(document.Url);
        Assert.True(extractor.LastDetailHealth!.IsHealthy);
    }

    [Fact]
    public void MyFutureJobsSanitizedFixtureExtractsThreeListings()
    {
        var extractor = new TemplateDrivenExtractor(Templates["myfuturejobs.list.v1"]);

        var listings = extractor.ExtractListings(ReadFixture("myfuturejobs-list.sanitized.html"));

        Assert.Equal(3, listings.Count);
        var first = listings[0];
        Assert.Equal("Software Developer (.NET)", first.Get("title"));
        Assert.Equal("EVERWORKS IDC SDN BHD", first.Get("companyName"));
        Assert.Equal("Kuala Lumpur, Kuala Lumpur", first.Get("location"));
        Assert.Equal("522d05e2b58845cc839bf73f21f7325c", first.Get("externalId"));
        Assert.Equal(
            "https://candidates.myfuturejobs.gov.my/search-jobs/description?jobId=522d05e2b58845cc839bf73f21f7325c",
            first.Url);
        Assert.True(extractor.LastListingHealth.IsHealthy);

        // The optional third-source template deliberately has no detail rules.
        Assert.Null(extractor.ExtractDetail("<html><body><h1>ignored</h1></body></html>"));
    }

    [Fact]
    public void ScriptJsonIdStateAndDetailJsonPathsAreSupported()
    {
        var template = new SourceTemplate
        {
            SourceCode = "synthetic-source",
            DocumentType = SourceTemplateDocumentTypes.Html,
            EmbeddedStates =
            [
                new EmbeddedStateDefinition { Name = "CARD_DATA", Kind = EmbeddedStateKinds.ScriptJsonId, ScriptId = "card-data" }
            ],
            Listing = new ListingTemplate
            {
                CardsStrategy = CardStrategies.JsonArray,
                CardsState = "CARD_DATA",
                CardsJsonPath = "$.cards",
                UrlTemplate = "https://example.test/job/{externalId}",
                RequiredFields = ["title", "externalId", "url"],
                Fields = new Dictionary<string, FieldStrategy[]>
                {
                    ["title"] = [new FieldStrategy { Strategy = FieldStrategyKinds.Json, Path = "title" }],
                    ["externalId"] = [new FieldStrategy { Strategy = FieldStrategyKinds.Json, Path = "id" }]
                }
            },
            Detail = new DetailTemplate
            {
                Verified = false,
                RequiredFields = ["title"],
                Fields = new Dictionary<string, FieldStrategy[]>
                {
                    ["title"] = [new FieldStrategy { Strategy = FieldStrategyKinds.Json, Path = "CARD_DATA:$.detail.title" }]
                }
            }
        };
        const string html = """
            <!DOCTYPE html>
            <html><head>
            <script id="card-data" type="application/json">
            { "cards": [ { "id": "card-1", "title": "Synthetic card from script JSON" } ], "detail": { "title": "Synthetic detail from script JSON" } }
            </script>
            </head><body></body></html>
            """;

        var extractor = new TemplateDrivenExtractor(template);

        var listings = extractor.ExtractListings(html);
        Assert.Single(listings);
        Assert.Equal("Synthetic card from script JSON", listings[0].Get("title"));
        Assert.Equal("card-1", listings[0].Get("externalId"));
        Assert.Equal("https://example.test/job/card-1", listings[0].Url);
        Assert.True(extractor.LastListingHealth.IsHealthy);

        var detail = extractor.ExtractDetail(html);
        Assert.NotNull(detail);
        Assert.Equal("Synthetic detail from script JSON", detail!.Get("title"));
        Assert.True(extractor.LastDetailHealth!.IsHealthy);
    }

    [Fact]
    public void CssTextAndAttributeSuffixesAndRegexGroupsAreSupported()
    {
        var template = new SourceTemplate
        {
            SourceCode = "synthetic-source",
            DocumentType = SourceTemplateDocumentTypes.Html,
            Listing = new ListingTemplate
            {
                CardsStrategy = CardStrategies.Css,
                CardSelector = "div.synthetic-card",
                UrlTemplate = "https://example.test/job/{externalId}",
                RequiredFields = ["title", "externalId", "url"],
                Fields = new Dictionary<string, FieldStrategy[]>
                {
                    ["title"] = [new FieldStrategy { Strategy = FieldStrategyKinds.Css, Selector = "h2::text" }],
                    ["externalId"] =
                    [
                        new FieldStrategy
                        {
                            Strategy = FieldStrategyKinds.Css,
                            Selector = "a[data-id]::attr(data-id)",
                            Pattern = "id-([0-9]+)",
                            Group = 1
                        }
                    ]
                }
            }
        };
        const string html = """
            <div class="synthetic-card"><h2>Synthetic title A</h2><a data-id="id-42" href="#">open</a></div>
            <div class="synthetic-card"><h2>Synthetic title B</h2><a data-id="id-43" href="#">open</a></div>
            """;

        var extractor = new TemplateDrivenExtractor(template);
        var listings = extractor.ExtractListings(html);

        Assert.Equal(2, listings.Count);
        Assert.Equal("Synthetic title A", listings[0].Get("title"));
        Assert.Equal("42", listings[0].Get("externalId"));
        Assert.Equal("https://example.test/job/42", listings[0].Url);
        Assert.True(extractor.LastListingHealth.IsHealthy);
    }

    [Fact]
    public void HtmlParserHandlesMalformedMarkupAndVoidElements()
    {
        const string malformed = """
            <div class="card"><p>first<br>second<img src="x.png"><b>bold</b></p></div>
            </section>
            <span>third</span>
            <script>var x = "<div>inside script</div>";</script>
            <!-- comment with <div> -->
            <div class="unclosed">
            """;

        var document = HtmlDocument.Parse(malformed);

        Assert.Equal("firstsecondbold", document.QuerySelector("p")!.GetTextContent().Trim());
        Assert.NotNull(document.QuerySelector("img"));
        Assert.Equal(2, document.QuerySelectorAll("div").Count);
        var cards = document.QuerySelectorAll("div.card");
        Assert.Single(cards);
        Assert.Equal("bold", cards[0].QuerySelector("b")!.GetTextContent());
        Assert.Equal("third", document.QuerySelector("span")!.GetTextContent());
        Assert.Contains("inside script", document.QuerySelector("script")!.GetRawTextContent());
    }

    [Fact]
    public void CssSelectorSupportsDocumentedSubset()
    {
        const string html = """
            <html><body>
            <div id="root" class="a b"><ul><li class="item"><a href="/one" data-jk="jk1">One</a></li>
            <li class="item"><a href="/two">Two</a></li></ul></div>
            </body></html>
            """;

        var document = HtmlDocument.Parse(html);

        Assert.Equal(2, document.QuerySelectorAll("li.item").Count);
        Assert.Equal("root", document.QuerySelector("#root")!.GetAttribute("id"));
        Assert.Single(document.QuerySelectorAll(".a.b"));
        Assert.Equal("One", document.QuerySelector("li.item a[data-jk=jk1]")!.GetTextContent());
        Assert.Equal("Two", document.QuerySelectorAll("li.item > a").Last().GetTextContent());
        Assert.Equal("jk1", document.QuerySelector("a[data-jk]")!.GetAttribute("data-jk"));
    }

    private static string ReadFixture(string name) => File.ReadAllText(Path.Combine(FixturesDirectory(), name));

    private static string FixturesDirectory() => Path.Combine(RepoRoot(), "backend", "JobPilot.Tests", "Fixtures", "Templates");

    private static string TemplatesDirectory() =>
        Path.Combine(RepoRoot(), "backend", "JobPilot.Infrastructure", "Discovery", "Templates");

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "JobPilot.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate JobPilot.slnx above the test output directory.");
    }
}

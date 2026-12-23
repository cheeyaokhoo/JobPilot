using System.Text.RegularExpressions;

namespace JobPilot.Application.Matching;

public enum CareerRelevance { Uncertain, Relevant, Irrelevant }

public static class CareerPolicy
{
    // Shared by manual results, semantic cache keys and unpublished digest drafts.
    public const int Version = 2;

    private static string Title(string value)
    {
        var text = Policy.Normalize(value).Replace('-', ' ');
        return Regex.Replace(text, @"\b(junior|senior|jr|sr|entry level)\b\.?\s*", "").Trim();
    }

    private sealed class Family(string roles, string duties)
    {
        public Regex Roles { get; } = Phrase(roles);
        public Regex Duties { get; } = Phrase(duties);
    }
    // A duty must describe an action and its object. A tool name or a colleague's title is insufficient.
    private static readonly Family Software = new(
        @"(software|backend|back end|front end|frontend|full stack|fullstack|web|mobile|\.net|java|python|application) (engineer|developer|programmer)|programmer",
        @"(build|building|develop|developing|maintain|implement|design|write|writing|code) (and maintain )?(scalable |backend |web |restful |rest |software |automated )?(apis?|applications?|services?|software|code|microservices|test frameworks?|test scripts?)");
    private static readonly Family[] Families =
    [
        Software,
        new(@"(digital )?content (creator|producer)|video (editor|producer|production assistant)",
            @"(produce|edit|film|create|shoot) (digital |social media |promotional |marketing )?(content|videos?|footage|interviews?|podcasts?)"),
        new(@"account executive|sales (representative|executive|associate)",
            @"(close deals|meet sales targets|sell products|manage customer accounts|generate sales leads)"),
        new(@"accountant|accounts? executive finance|accounting executive|bookkeeper",
            @"(prepare financial statements|reconcile accounts|maintain ledgers|perform audits)"),
        new(@"(registered |staff )?nurse|nursing officer", @"(administer medication|provide patient care|monitor patients)"),
        new(@"(human resources|hr) (executive|specialist|officer)", @"(manage payroll|screen applicants|coordinate recruitment)")
    ];

    private static Regex Phrase(string expression) =>
        new(@"(?<![\p{L}\p{N}_#+])(?:" + expression + @")(?![\p{L}\p{N}_#+])",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static readonly Regex Adjacent = Phrase("devops engineer|qa automation engineer|test automation engineer|site reliability engineer");
    private static readonly Regex Automation = Phrase("(automate|maintain|build) (deployments|test suites|pipelines)");
    private static readonly Regex OtherOccupation = Phrase("recruiter|recruitment consultant|sales executive|content producer|trainer");

    public static CareerRelevance Classify(Preferences profile, Candidate candidate, Analysis? semantic = null) =>
        Assess(profile, candidate, semantic, out _);

    public static bool CanResolve(Preferences profile, Candidate candidate)
    {
        Assess(profile, candidate, null, out var canResolve);
        return canResolve;
    }

    private static CareerRelevance Assess(Preferences profile, Candidate candidate, Analysis? semantic, out bool canResolve)
    {
        canResolve = false;
        var roles = profile.Roles.Select(Title).Where(x => x.Length > 0 &&
            x is not ("manager" or "executive" or "assistant" or "senior" or "lead" or "junior") &&
            !profile.Skills.Contains(x)).ToArray();
        if (roles.Length == 0) return CareerRelevance.Uncertain;
        var title = Title(candidate.Job.Title);
        var description = Policy.Normalize(candidate.Description ?? "");
        var technicalNeighbor = Adjacent.IsMatch(title);
        var titleFamilies = Families.Where(f => f.Roles.IsMatch(title)).ToArray();
        var duties = Families.Where(f => f.Duties.IsMatch(description)).ToArray();
        var targets = Families.Where(f => roles.Any(r => f.Roles.IsMatch(r))).ToArray();
        var direct = roles.Any(r => Policy.Contains(title, r));
        var equivalent = titleFamilies.Intersect(targets).Any();
        var alignedDuties = duties.Intersect(targets).Any();
        var conflicting = duties.Length > 0 && !alignedDuties && targets.Length > 0;
        var software = targets.Contains(Software);

        if (direct || equivalent)
        {
            // Guard against a quoted role in a different occupation, or a misleading heading.
            if (conflicting || (targets.Length > 0 && titleFamilies.Except(targets).Any() && !alignedDuties) ||
                OtherOccupation.IsMatch(title) && !roles.Contains(title) && software && targets.Length == 1)
                return CareerRelevance.Irrelevant;
            return CareerRelevance.Relevant;
        }
        if (titleFamilies.Length > 0 && targets.Length > 0 || conflicting) return CareerRelevance.Irrelevant;
        if (technicalNeighbor && software && alignedDuties) return CareerRelevance.Relevant;
        // Only an independently corroborated adjacent or ambiguous role can be resolved by semantic analysis.
        canResolve = alignedDuties || technicalNeighbor && software && Automation.IsMatch(description);
        if (canResolve)
            return semantic?.RoleMatch >= 80 ? CareerRelevance.Relevant : CareerRelevance.Uncertain;
        return string.IsNullOrWhiteSpace(description) || technicalNeighbor && software || title is "associate" or "specialist"
            ? CareerRelevance.Uncertain : CareerRelevance.Irrelevant;
    }
}

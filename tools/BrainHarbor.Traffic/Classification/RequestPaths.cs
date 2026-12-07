namespace BrainHarbor.Traffic.Classification;

/// <summary>
/// Path rules, written once and used in two places: inside the KQL sent to
/// Log Analytics (RE2) and in the unit tests (.NET Regex). Keep the syntax to
/// what both engines share — no lookarounds, no backreferences.
/// </summary>
public static class RequestPaths
{
    /// <summary>
    /// Paths only a scanner asks for: this site has no PHP, no WordPress, no
    /// dotfiles and no admin consoles at these addresses. Any request for one
    /// is a probe, whatever its user agent claims. BrainHarbor's own /admin is
    /// deliberately NOT here — only "admin." (admin.php and friends) — and nor
    /// is our own /js/vendor/ (the App Insights SDK): only a root /vendor/ is
    /// a probe (PHP Composer's folder).
    /// </summary>
    public const string ProbePattern =
        // Extensions only at the end of a segment (a fingerprinted asset like
        // site.gz4k1x.css must not count); dotfiles at the start of a segment.
        @"(?i)(\.(php|asp|aspx|jsp|cgi|sql|bak|old|zip|tar|gz|ini|yml|yaml)($|/)|/\.(env|git|svn|ds_store|htaccess|aws|ssh)"
        + @"|wp-|wordpress|phpmyadmin|xmlrpc|/cgi-bin|^/vendor/|/actuator|/admin\.|/administrator|/boaform|/hnap1|/owa/|/autodiscover"
        + @"|/solr|/telescope|/debug|/console|/server-status|/manager/html|/jenkins|/geoserver|/remote/login|/sdk|/ecp/|/druid|/v2/_catalog|/containers/json)";

    /// <summary>Static files and machine-readable resources rather than pages.</summary>
    public const string AssetPattern =
        @"(?i)(^/(css|js|img|images|lib|_framework|_content)/|\.(css|js|mjs|png|jpe?g|gif|svg|ico|webp|avif|woff2?|ttf|map|webmanifest|txt|xml)$)";
}

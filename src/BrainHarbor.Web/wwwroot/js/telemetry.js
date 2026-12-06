/*
 * Application Insights in the browser (WI-584): page views and a count of
 * unique visitors. /privacy describes exactly this, so keep the two in step.
 *
 * - Query strings and fragments are stripped from every URL before sending,
 *   and the referring page is not sent at all (/privacy does not list it).
 *   /trials?zip=…&lat=…&lon=… carries a reader's location; /privacy promises
 *   it never reaches Microsoft.
 * - The page-view name is the path, never document.title (/search puts the
 *   reader's query in the title).
 * - Ajax/fetch capture, exception capture, the sessionStorage send buffer
 *   and SDK self-diagnostics are all off: traffic only.
 * - No CDN config fetch: the SDK is served from our own /js/vendor and talks
 *   only to the ingestion endpoint in the connection string.
 * - A browser in a Europe/* (or other EU/EEA, or UTC) time zone gets no
 *   cookies and no storage (EU cookie law). Its visits still count; it just cannot be recognized
 *   as returning.
 *
 * The connection string comes from this script tag's data attribute, which
 * the layout renders only when APPLICATIONINSIGHTS_CONNECTION_STRING is set.
 */
(function () {
    'use strict';

    var tag = document.currentScript;
    var connectionString = tag && tag.getAttribute('data-connection-string');
    var sdk = window.Microsoft && window.Microsoft.ApplicationInsights;
    if (!connectionString || !sdk || !sdk.ApplicationInsights) {
        return;
    }

    var timeZone = '';
    try {
        timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone || '';
    } catch (e) {
        timeZone = '';
    }
    // EU/EEA zones that are not under Europe/*, plus zones that say nothing
    // about where the reader is (privacy-hardened browsers report UTC). When
    // in doubt, no cookies: the visit still counts, it just is not linked to
    // a later one.
    var noCookieZones = [
        'Atlantic/Canary', 'Atlantic/Madeira', 'Atlantic/Azores', 'Africa/Ceuta',
        'Asia/Nicosia', 'Asia/Famagusta', 'Atlantic/Reykjavik', 'Atlantic/Faroe',
        'Arctic/Longyearbyen', 'Indian/Reunion', 'Indian/Mayotte', 'America/Guadeloupe',
        'America/Martinique', 'America/Cayenne', 'America/St_Barthelemy', 'America/Marigot', 'UTC', 'GMT', 'Etc/UTC', 'Etc/GMT', 'Universal', 'Zulu'
    ];
    var noCookies = timeZone === ''
        || timeZone.indexOf('Europe/') === 0
        || timeZone.indexOf('Etc/') === 0
        || noCookieZones.indexOf(timeZone) >= 0;

    function withoutQuery(value) {
        if (typeof value !== 'string') {
            return value;
        }
        var cut = value.search(/[?#]/);
        return cut < 0 ? value : value.substring(0, cut);
    }

    var urlFields = ['uri', 'url', 'target'];

    function scrub(item) {
        // The operation name is location.pathname + hash. In SDK v3 it lives
        // on ext.trace.name and only becomes the ai.operation.name tag when
        // the envelope is built, so both places are scrubbed.
        var tags = item && item.tags;
        if (tags && typeof tags['ai.operation.name'] === 'string') {
            tags['ai.operation.name'] = withoutQuery(tags['ai.operation.name']);
        }
        var trace = item && item.ext && item.ext.trace;
        if (trace && typeof trace.name === 'string') {
            trace.name = withoutQuery(trace.name);
        }
        var data = item && item.baseData;
        if (!data) {
            return true;
        }
        // The page-view name defaults to document.title, and /search puts the
        // reader's own words there ("Search: <query>"). /privacy says we note
        // which PAGES you open, so the name is the path and nothing else.
        if (typeof data.name === 'string') {
            data.name = window.location.pathname;
        }
        // The referring page is not on /privacy's list of what we note, so it
        // is not sent at all — not even with its query stripped.
        delete data.refUri;
        for (var i = 0; i < urlFields.length; i++) {
            if (typeof data[urlFields[i]] === 'string') {
                data[urlFields[i]] = withoutQuery(data[urlFields[i]]);
            }
        }
        var props = data.properties;
        if (props) {
            for (var key in props) {
                if (Object.prototype.hasOwnProperty.call(props, key)) {
                    props[key] = withoutQuery(props[key]);
                }
            }
        }
        return true;
    }

    var appInsights = new sdk.ApplicationInsights({
        config: {
            connectionString: connectionString,
            disableAjaxTracking: true,
            disableFetchTracking: true,
            enableAutoRouteTracking: false,
            disableCookiesUsage: noCookies,
            isStorageUseDisabled: noCookies,
            // Traffic only. Browser error reports can carry the page URL
            // (inline scripts on /trials?zip=… name it in their stack frames),
            // the send buffer would copy page data into sessionStorage, and
            // SDK self-diagnostics are free text — none of it is on /privacy.
            disableExceptionTracking: true,
            enableSessionStorageBuffer: false,
            loggingLevelTelemetry: 0,
            // By default the SDK fetches a feature-flag file from
            // js.monitor.azure.com on every page load. That is a request to a
            // third party carrying the reader's IP for nothing we use; the
            // only network traffic should be telemetry to our own resource.
            extensionConfig: {
                AppInsightsCfgSyncPlugin: { cfgUrl: '', syncMode: 0 }
            }
        }
    });
    appInsights.loadAppInsights();
    appInsights.addTelemetryInitializer(scrub);
    appInsights.trackPageView({
        name: window.location.pathname,
        uri: withoutQuery(window.location.href)
    });

    window.appInsights = appInsights;
})();

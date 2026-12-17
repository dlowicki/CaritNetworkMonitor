using CaritNetworkMonitor.Models;

namespace CaritNetworkMonitor.Services;

public class DiagnosisService
{
    public DiagnosisResult Evaluate(
        MonitoringSnapshot snapshot)
    {
        var lan = snapshot.Lan;
        var wan = snapshot.Wan;
        var dns = snapshot.Dns;
        var http = snapshot.Http;
        var quality = snapshot.Quality;

        string evidence =
            $"LAN: {Describe(lan)} | " +
            $"WAN: {Describe(wan)} | " +
            $"DNS: {Describe(dns)} | " +
            $"HTTPS: {Describe(http)} | " +
            $"QUALITÄT: {Describe(quality)}";

        DiagnosisResult Result(
            string code,
            string description)
        {
            return new DiagnosisResult(
                code,
                description,
                evidence
            );
        }

        bool lanReachable =
            lan.State is ProbeState.Good
                or ProbeState.Partial;

        bool wanReachable =
            wan.State is ProbeState.Good
                or ProbeState.Partial;

        // Externe Ping-Ziele nicht erreichbar
        if (wan.State == ProbeState.Down)
        {
            var changedAt =
                lan.State == ProbeState.Down &&
                lan.ChangedAt > wan.ChangedAt
                    ? lan.ChangedAt
                    : wan.ChangedAt;

            bool httpAligned =
                (http.State is ProbeState.Good
                    or ProbeState.Partial
                    or ProbeState.Down) &&
                http.ObservedAt >= changedAt;

            if (!httpAligned)
            {
                return Result(
                    "ICMP_UNCONFIRMED",
                    "WAN-Pings fehlgeschlagen. " +
                    "Warte auf aktuelle HTTPS-Messung."
                );
            }

            // Webdienste antworten trotz ICMP-Ausfall
            if (http.HttpReplies > 0)
            {
                return Result(
                    "ICMP_FILTERED",
                    "WAN-Pings fehlgeschlagen, " +
                    "HTTPS liefert weiterhin Antworten. " +
                    "Mögliche ICMP-Filterung."
                );
            }

            if (http.State == ProbeState.Down &&
                !http.AllTlsErrors)
            {
                if (lan.State == ProbeState.Down)
                {
                    return Result(
                        "NETWORK_DOWN",
                        "Verdacht auf Netzwerkausfall: " +
                        "LAN, WAN und HTTPS nicht erreichbar."
                    );
                }

                if (lanReachable && !http.AllDnsErrors)
                {
                    return Result(
                        "WAN_DOWN",
                        "Verdacht auf WAN-Störung: " +
                        "LAN erreichbar, WAN und HTTPS " +
                        "fehlgeschlagen."
                    );
                }
            }

            return Result(
                "ICMP_UNCONFIRMED",
                "WAN-Pings fehlgeschlagen. " +
                "Ursache noch nicht eindeutig eingrenzbar."
            );
        }

        // Lokales Netzwerk
        if (lan.State == ProbeState.Down)
        {
            return Result(
                "LAN_DOWN",
                "Lokale Ping-Ziele nicht erreichbar. " +
                "LAN oder ICMP-Erreichbarkeit überprüfen."
            );
        }

        // DNS-Störung
        if (dns.State == ProbeState.Down)
        {
            return Result(
                "DNS_FAILURE",
                wanReachable
                    ? "DNS-Auflösung fehlgeschlagen, " +
                      "externe Ping-Ziele erreichbar."
                    : "DNS-Auflösung fehlgeschlagen. " +
                      "Internet-Erreichbarkeit nicht bestätigt."
            );
        }

        // HTTPS-Störung
        if (http.State == ProbeState.Down)
        {
            if (http.AllTlsErrors)
            {
                return Result(
                    "TLS_ERROR",
                    "HTTPS-Prüfungen melden TLS-Fehler."
                );
            }

            if (http.HttpReplies > 0)
            {
                return Result(
                    "HTTPS_STATUS_ERROR",
                    "Webdienste antworten, liefern jedoch " +
                    "nicht die erwarteten HTTP-Statuscodes."
                );
            }

            if (http.AllDnsErrors)
            {
                return Result(
                    "HTTPS_DNS_ERROR",
                    "HTTPS-Prüfungen melden DNS-Fehler."
                );
            }

            return Result(
                "HTTPS_FAILURE",
                "Alle HTTPS-Prüfungen fehlgeschlagen."
            );
        }

        // Teilweise Störungen
        if (dns.State == ProbeState.Partial)
        {
            return Result(
                "DNS_PARTIAL",
                "Einzelne DNS-Ziele nicht erreichbar."
            );
        }

        if (http.State == ProbeState.Partial)
        {
            return Result(
                "HTTPS_PARTIAL",
                "Einzelne HTTPS-Prüfungen fehlgeschlagen."
            );
        }

        if (lan.State == ProbeState.Partial ||
            wan.State == ProbeState.Partial)
        {
            return Result(
                "TARGET_PARTIAL",
                "Einzelne Ping-Ziele nicht erreichbar."
            );
        }

        // Eingeschränkte Netzwerkqualität
        if (quality.State == ProbeState.Degraded)
        {
            return Result(
                "DEGRADED",
                "Erhöhte Latenz, Paketverlust " +
                "oder RTT-Schwankungen festgestellt."
            );
        }

        // Fehlende oder veraltete Messwerte
        if (lan.State != ProbeState.Good ||
            wan.State != ProbeState.Good ||
            dns.State != ProbeState.Good ||
            http.State != ProbeState.Good ||
            quality.State != ProbeState.Good)
        {
            return Result(
                "UNKNOWN",
                "Noch keine vollständige " +
                "aktuelle Bewertungsgrundlage."
            );
        }

        // Nach einer Zustandsänderung auf aktuelle
        // DNS- und HTTPS-Bestätigung warten.
        var pingChangedAt =
            lan.ChangedAt > wan.ChangedAt
                ? lan.ChangedAt
                : wan.ChangedAt;

        var lastRelevantChange =
            pingChangedAt > dns.ChangedAt
                ? pingChangedAt
                : dns.ChangedAt;

        if (dns.ObservedAt < pingChangedAt ||
            http.ObservedAt < lastRelevantChange)
        {
            return Result(
                "UNKNOWN",
                "Warte auf aktuelle DNS- und " +
                "HTTPS-Bestätigung."
            );
        }

        return Result(
            "HEALTHY",
            "Alle Überwachungsgruppen melden " +
            "unauffällige Messwerte."
        );
    }

    private static string Describe(
        ProbeSummary summary)
    {
        if (summary.ObservedAt == DateTime.MinValue)
        {
            return $"{summary.State} " +
                   $"({summary.Details})";
        }

        return $"{summary.State} " +
               $"({summary.Details}; " +
               $"UTC {summary.ObservedAt:O})";
    }
}
const $ = id => document.getElementById(id);

function formatDate(value) {
    if (!value) return "–";

    const date = new Date(value);

    if (Number.isNaN(date.getTime())) return "–";

    return date.toLocaleString("de-DE");
}

function formatMs(value) {
    if (value === null || value === undefined) {
        return "–";
    }

    return Number(value).toLocaleString("de-DE", {
        maximumFractionDigits: 1
    }) + " ms";
}

function formatDuration(value) {
    if (value === null || value === undefined) {
        return "–";
    }

    return Number(value).toLocaleString("de-DE", {
        maximumFractionDigits: 1
    }) + " Sek.";
}

function statusClass(status) {
    switch (status) {
        case "Good":
        case "ONLINE":
        case "HEALTHY":
            return "good";

        case "Partial":
        case "Degraded":
        case "DEGRADED":
        case "TARGET_PARTIAL":
        case "DNS_PARTIAL":
        case "HTTPS_PARTIAL":
        case "ICMP_FILTERED":
        case "ICMP_UNCONFIRMED":
            return "warning";

        case "Down":
        case "FAILED":
        case "LAN_DOWN":
        case "WAN_DOWN":
        case "NETWORK_DOWN":
        case "DNS_FAILURE":
        case "HTTPS_FAILURE":
        case "HTTPS_STATUS_ERROR":
        case "HTTPS_DNS_ERROR":
        case "TLS_ERROR":
            return "danger";

        default:
            return "unknown";
    }
}

function statusLabel(status) {
    const labels = {
        Good: "OK",
        Partial: "Teilweise gestört",
        Down: "Nicht erreichbar",
        Degraded: "Beeinträchtigt",
        Unknown: "Unbekannt",
        Disabled: "Deaktiviert",
        ONLINE: "Erreichbar",
        FAILED: "Fehler",
        STALE: "Veraltet",
        UNKNOWN: "Unbekannt",
        OPEN: "Laufend",
        CLOSED: "Abgeschlossen",
        INTERRUPTED: "Unterbrochen"
    };

    return labels[status] || status;
}

function createBadge(status) {
    const badge = document.createElement("span");

    badge.className = "pill " + statusClass(status);
    badge.textContent = statusLabel(status);

    return badge;
}

function addCell(row, value) {
    const cell = document.createElement("td");

    if (value instanceof Node) {
        cell.appendChild(value);
    } else {
        cell.textContent = value ?? "–";
    }

    row.appendChild(cell);
}

function renderMetrics(groups, targets) {
    const container = $("metrics");
    container.replaceChildren();

    const groupLabels = {
        LAN: "Lokales Netzwerk",
        WAN: "Internet-Ping",
        DNS: "DNS-Auflösung",
        HTTPS: "Webdienste"
    };

    groups
        .filter(group => group.name !== "Qualität")
        .forEach(group => {

            const matchingTargets = targets.filter(target =>
                target.type.toUpperCase() === group.name &&
                target.status === "ONLINE" &&
                target.responseTimeMs !== null
            );

            const average = matchingTargets.length
                ? matchingTargets.reduce(
                    (sum, target) =>
                        sum + target.responseTimeMs, 0
                ) / matchingTargets.length
                : null;

            const card = document.createElement("article");
            card.className = "metric";

            const title = document.createElement("strong");
            title.textContent =
                groupLabels[group.name] || group.name;

            const value = document.createElement("div");
            value.className = "value";
            value.textContent = formatMs(average);

            const label = document.createElement("small");
            label.textContent = "Ø aktuelle Antwortzeit";

            const details = document.createElement("p");
            details.textContent = group.details;

            card.append(
                title,
                value,
                label,
                createBadge(group.status),
                details
            );

            container.appendChild(card);
        });
}

function renderTargets(targets) {
    const body = $("targets-body");
    body.replaceChildren();

    targets.forEach(target => {
        const row = document.createElement("tr");

        addCell(row, target.name);
        addCell(row, target.type);
        addCell(row, target.address);
        addCell(row, createBadge(target.status));
        addCell(row, formatMs(target.responseTimeMs));
        addCell(row, formatDate(target.timestamp));
        addCell(row, target.details);

        body.appendChild(row);
    });
}

function renderEvents(events) {
    const body = $("events-body");
    body.replaceChildren();

    events.forEach(event => {
        const row = document.createElement("tr");

        addCell(row, formatDate(event.startTime));
        addCell(row, createBadge(event.code));
        addCell(row, event.description);
        addCell(row, formatDuration(event.durationSeconds));
        addCell(row, statusLabel(event.status));

        body.appendChild(row);
    });
}

function renderOverview(data) {

    window.CaritLiveMonitor?.update(data);

    $("version").textContent =
        "Version " + data.application.version;

    $("location").textContent =
        `${data.application.customer} · ` +
        `${data.application.location} · ${data.computer}`;

    const code = data.diagnosisEnabled
        ? data.diagnosis.code
        : "DIAGNOSE DEAKTIVIERT";

    $("diagnosis-code").textContent = code;

    $("diagnosis-description").textContent =
        data.diagnosisEnabled
            ? data.diagnosis.description
            : "Die automatische Diagnose ist deaktiviert.";

    $("diagnosis").className =
        "diagnosis " + statusClass(code);

    renderMetrics(data.groups, data.targets);
    renderTargets(data.targets);
    renderEvents(data.recentEvents);

    const quality = data.groups.find(
        group => group.name === "Qualität"
    );

    $("quality").textContent =
        quality
            ? `${statusLabel(quality.status)} – ${quality.details}`
            : "Noch keine Messwerte.";

    $("last-update").textContent =
        formatDate(data.timestamp);

    $("live-status").textContent =
        data.serviceMode ? "Windows-Dienst · Live" : "Konsole · Live";

    $("live-status").className = "live-status good";
}

async function loadOverview() {
    try {
        const response = await fetch("/api/overview", {
            cache: "no-store",
            signal: AbortSignal.timeout(8000)
        });

        if (!response.ok) {
            throw new Error(
                `HTTP-Fehler ${response.status}`);
        }

        const data = await response.json();

        renderOverview(data);

    } catch (error) {
        $("live-status").textContent =
            "Verbindung unterbrochen";

        $("live-status").className =
            "live-status danger";

        $("diagnosis").className =
            "diagnosis unknown";

        $("diagnosis-code").textContent =
            "Keine aktuellen Daten";

        $("diagnosis-description").textContent =
            "Der Monitoring-Dienst antwortet momentan nicht. " +
            "Die übrigen angezeigten Messwerte können veraltet sein.";

        console.error("Dashboard-Fehler:", error);

    } finally {
        setTimeout(loadOverview, 5000);
    }
}

loadOverview();
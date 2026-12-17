(() => {
    "use strict";

    const byId = id => document.getElementById(id);

    let currentPage = 1;
    let activeRequest = null;

    const statusLabels = {
        OPEN: "Laufend",
        CLOSED: "Abgeschlossen",
        INTERRUPTED: "Unterbrochen"
    };

    const reasonLabels = {
        STATE_CHANGED: "Diagnosezustand geändert",
        MONITOR_STOPPED: "Überwachung beendet",
        MONITOR_RESTARTED: "Überwachung neu gestartet",
        INSUFFICIENT_EVIDENCE: "Unzureichende Messdaten"
    };

    const codeLabels = {
        HEALTHY: "Keine Auffälligkeiten",
        UNKNOWN: "Unbekannter Zustand",
        LAN_DOWN: "Lokaler Netzwerkausfall",
        WAN_DOWN: "Internetausfall",
        NETWORK_DOWN: "Netzwerkausfall",
        TARGET_DOWN: "Überwachungsziel nicht erreichbar",
        ICMP_UNCONFIRMED: "ICMP-Ausfall nicht bestätigt",
        ICMP_FILTERED: "ICMP möglicherweise gefiltert",
        DNS_FAILURE: "DNS-Störung",
        DNS_PARTIAL: "Teilweise DNS-Störung",
        HTTPS_FAILURE: "HTTPS-Störung",
        HTTPS_PARTIAL: "Teilweise HTTPS-Störung",
        HTTPS_STATUS_ERROR: "HTTP-Statusfehler",
        HTTPS_DNS_ERROR: "HTTPS-DNS-Fehler",
        TLS_ERROR: "TLS-Fehler",
        TARGET_PARTIAL: "Teilweiser Zielausfall",
        DEGRADED: "Eingeschränkte Verbindungsqualität"
    };

    function formatDate(value) {
        if (!value) {
            return "—";
        }

        const date = new Date(value);

        if (Number.isNaN(date.getTime())) {
            return "—";
        }

        return date.toLocaleString("de-DE");
    }

    function formatDuration(seconds, status) {
        if (status === "OPEN") {
            return "Laufend";
        }

        if (status === "INTERRUPTED") {
            return "Unbekannt";
        }

        if (
            seconds === null ||
            !Number.isFinite(seconds) ||
            seconds < 0
        ) {
            return "—";
        }

        if (seconds < 1) {
            return `${seconds.toFixed(2)} Sek.`;
        }

        const total = Math.round(seconds);
        const days = Math.floor(total / 86400);
        const hours = Math.floor((total % 86400) / 3600);
        const minutes = Math.floor((total % 3600) / 60);
        const remainingSeconds = total % 60;

        const parts = [];

        if (days > 0) {
            parts.push(`${days} T.`);
        }

        if (hours > 0) {
            parts.push(`${hours} Std.`);
        }

        if (minutes > 0) {
            parts.push(`${minutes} Min.`);
        }

        parts.push(`${remainingSeconds} Sek.`);

        return parts.join(" ");
    }

    function getCodeColor(code) {
        const criticalCodes = [
            "LAN_DOWN",
            "WAN_DOWN",
            "NETWORK_DOWN",
            "TARGET_DOWN",
            "DNS_FAILURE",
            "HTTPS_FAILURE"
        ];

        if (criticalCodes.includes(code)) {
            return "critical";
        }

        if (code === "HEALTHY") {
            return "good";
        }

        if (code === "UNKNOWN") {
            return "neutral";
        }

        return "warning";
    }

    function getStatusColor(status) {
        switch (status) {
            case "OPEN":
                return "running";

            case "CLOSED":
                return "good";

            case "INTERRUPTED":
                return "warning";

            default:
                return "neutral";
        }
    }

    function createBadge(text, color) {
        const badge = document.createElement("span");

        badge.className = `incident-badge ${color}`;
        badge.textContent = text;

        return badge;
    }

    function addCell(row, value) {
        const cell = document.createElement("td");

        if (value instanceof Node) {
            cell.appendChild(value);
        } else {
            cell.textContent = value ?? "—";
        }

        row.appendChild(cell);

        return cell;
    }

    function addDetail(container, label, value) {
        const paragraph = document.createElement("p");
        const heading = document.createElement("strong");

        heading.textContent = `${label}: `;

        paragraph.appendChild(heading);
        paragraph.appendChild(
            document.createTextNode(String(value ?? "—"))
        );

        container.appendChild(paragraph);
    }

    function createDetails(item) {
        const details = document.createElement("details");
        details.className = "incident-details";

        const summary = document.createElement("summary");
        summary.textContent = "Anzeigen";

        details.appendChild(summary);

        const content = document.createElement("div");
        content.className = "incident-details-content";

        addDetail(content, "Ereignis-ID", item.id);

        addDetail(
            content,
            "Störungsart",
            codeLabels[item.code] ?? item.code
        );

        addDetail(
            content,
            "Beschreibung",
            item.description
        );

        addDetail(
            content,
            "Beginn",
            formatDate(item.startTime)
        );

        addDetail(
            content,
            "Ende",
            formatDate(item.endTime)
        );

        addDetail(
            content,
            "Dauer",
            formatDuration(
                item.durationSeconds,
                item.status
            )
        );

        addDetail(
            content,
            "Status",
            statusLabels[item.status] ?? item.status
        );

        addDetail(
            content,
            "Beendigungsgrund",
            reasonLabels[item.endReason]
                ?? item.endReason
                ?? "Nicht erfasst"
        );

        addDetail(
            content,
            "Diagnosegrundlage",
            item.evidence
                ?? "Keine zusätzlichen Diagnosedaten vorhanden."
        );

        details.appendChild(content);

        return details;
    }

    function renderIncidents(items) {
        const tbody = byId("incident-table-body");

        tbody.replaceChildren();

        if (!items.length) {
            const row = document.createElement("tr");
            const cell = document.createElement("td");

            cell.colSpan = 7;

            cell.textContent =
                "Keine passenden Ereignisse vorhanden.";

            row.appendChild(cell);
            tbody.appendChild(row);

            return;
        }

        for (const item of items) {
            const row = document.createElement("tr");

            addCell(row, formatDate(item.startTime));

            addCell(
                row,
                createBadge(
                    item.code,
                    getCodeColor(item.code)
                )
            );

            addCell(row, item.description);

            addCell(row, formatDate(item.endTime));

            addCell(
                row,
                formatDuration(
                    item.durationSeconds,
                    item.status
                )
            );

            addCell(
                row,
                createBadge(
                    statusLabels[item.status] ?? item.status,
                    getStatusColor(item.status)
                )
            );

            addCell(row, createDetails(item));

            tbody.appendChild(row);
        }
    }

    function updateCodeOptions(codes, kind) {
        const select = byId("incident-code");
        const selected = select.value;

        select.replaceChildren();

        select.add(
            new Option(
                kind === "diagnosis"
                    ? "Alle Störungen"
                    : "Alle Ping-Ausfälle",
                ""
            )
        );

        if (kind === "diagnosis") {
            select.add(
                new Option("Alle Zustände", "*")
            );
        }

        for (const code of codes) {
            const label = codeLabels[code] ?? code;

            select.add(
                new Option(`${label} (${code})`, code)
            );
        }

        const exists = Array.from(select.options)
            .some(option => option.value === selected);

        if (!exists && selected) {
            select.add(
                new Option(
                    codeLabels[selected] ?? selected,
                    selected
                )
            );
        }

        select.value = selected;
    }

    async function loadIncidents() {
        if (activeRequest) {
            activeRequest.abort();
        }

        const controller = new AbortController();
        activeRequest = controller;

        const message = byId("incident-message");
        const previous = byId("incident-previous");
        const next = byId("incident-next");

        message.classList.remove("error");
        message.textContent =
            "Störungshistorie wird geladen...";

        previous.disabled = true;
        next.disabled = true;

        byId("incident-table-body").replaceChildren();

        const params = new URLSearchParams({
            kind: byId("incident-kind").value,
            days: byId("incident-period").value,
            code: byId("incident-code").value,
            status: byId("incident-status").value,
            page: String(currentPage)
        });

        try {
            const response = await fetch(
                `/api/incidents?${params}`,
                {
                    cache: "no-store",
                    signal: AbortSignal.any([
                        controller.signal,
                        AbortSignal.timeout(10000)
                    ])
                }
            );

            if (!response.ok) {
                throw new Error(
                    `HTTP-Fehler ${response.status}`
                );
            }

            const data = await response.json();

            if (controller.signal.aborted) {
                return;
            }

            updateCodeOptions(data.codes, data.kind);

            renderIncidents(data.items);

            byId("incident-page").textContent =
                `Seite ${data.page}`;

            message.textContent =
                `${data.items.length} Ereignis(se) auf dieser Seite. ` +
                `Aktualisiert: ${new Date().toLocaleTimeString("de-DE")}`;

            previous.disabled = data.page <= 1;

            next.disabled =
                !data.hasMore || data.page >= 1000;

        } catch (error) {
            if (controller.signal.aborted) {
                return;
            }

            message.classList.add("error");

            message.textContent =
                `Störungshistorie konnte nicht geladen werden: ${error.message}`;

            previous.disabled = currentPage <= 1;

            console.error(
                "Fehler in der Störungshistorie:",
                error
            );
        } finally {
            if (activeRequest === controller) {
                activeRequest = null;
            }
        }
    }

    function initializeIncidents() {
        if (!byId("incident-history")) {
            return;
        }

        byId("incident-kind").addEventListener(
            "change",
            () => {
                updateCodeOptions(
                    [],
                    byId("incident-kind").value
                );

                byId("incident-code")
                    .replaceChildren(
                        new Option(
                            "Alle Störungen",
                            ""
                        )
                    );

                currentPage = 1;

                loadIncidents();
            }
        );

        for (const id of [
            "incident-period",
            "incident-code",
            "incident-status"
        ]) {
            byId(id).addEventListener("change", () => {
                currentPage = 1;
                loadIncidents();
            });
        }

        byId("incident-refresh").addEventListener(
            "click",
            () => {
                currentPage = 1;
                loadIncidents();
            }
        );

        byId("incident-previous").addEventListener(
            "click",
            () => {
                if (currentPage > 1) {
                    currentPage--;
                    loadIncidents();
                }
            }
        );

        byId("incident-next").addEventListener(
            "click",
            () => {
                if (currentPage < 1000) {
                    currentPage++;
                    loadIncidents();
                }
            }
        );

        loadIncidents();
    }

    if (document.readyState === "loading") {
        document.addEventListener(
            "DOMContentLoaded",
            initializeIncidents
        );
    } else {
        initializeIncidents();
    }
})();
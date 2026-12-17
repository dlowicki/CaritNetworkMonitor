(() => {
    "use strict";

    const byId = id => document.getElementById(id);

    const tableLabels = {
        Measurements: "Ping-Messwerte",
        DnsMeasurements: "DNS-Messwerte",
        HttpMeasurements: "HTTPS-Messwerte",
        QualityMetrics: "Verbindungsqualität",
        Incidents: "Ping-Ausfälle",
        DiagnosisEvents: "Netzwerkdiagnosen"
    };

    const statusLabels = {
        COMPLETED: "Abgeschlossen",
        PREVIEW: "Testlauf",
        LIMIT_REACHED: "Paketlimit erreicht",
        CANCELLED: "Abgebrochen",
        FAILED: "Fehler"
    };

    function formatBytes(bytes) {

        if (!Number.isFinite(bytes) || bytes < 0) {
            return "—";
        }

        const units = [
            "B",
            "KB",
            "MB",
            "GB",
            "TB"
        ];

        let value = bytes;
        let index = 0;

        while (
            value >= 1000 &&
            index < units.length - 1
        ) {
            value /= 1000;
            index++;
        }

        return `${value.toLocaleString("de-DE", {
            maximumFractionDigits: 2
        })} ${units[index]}`;
    }

    function addCell(row, text) {

        const cell = document.createElement("td");

        cell.textContent = text ?? "—";

        row.appendChild(cell);

        return cell;
    }

    function renderMode(data) {

        const badge = byId("retention-mode");

        badge.className = "retention-badge";

        if (!data.enabled) {

            badge.textContent = "Deaktiviert";

        } else if (data.validationError) {

            badge.textContent = "Konfigurationsfehler";

            badge.classList.add("error");

        } else if (data.dryRun) {

            badge.textContent = "Testmodus";

            badge.classList.add("preview");

        } else {

            badge.textContent = "Aktiv";

            badge.classList.add("active");
        }
    }

    function renderTables(data) {

        const tbody = byId("retention-table-body");

        tbody.replaceChildren();

        const resultTables =
            data.lastRun?.tables ?? [];

        for (const rule of data.rules) {

            const result = resultTables.find(
                table => table.table === rule.table
            );

            const row = document.createElement("tr");

            addCell(
                row,
                tableLabels[rule.table] ?? rule.table
            );

            addCell(
                row,
                `${rule.retentionDays} Tage`
            );

            addCell(
                row,
                result
                    ? result.rows.toLocaleString("de-DE")
                    : "—"
            );

            addCell(
                row,
                result
                    ? statusLabels[result.status]
                        ?? result.status
                    : "Noch nicht ausgeführt"
            );

            tbody.appendChild(row);
        }
    }

    function renderRetention(data) {

        renderMode(data);

        const sizes = [
            data.databaseBytes,
            data.walBytes,
            data.shmBytes
        ];

        const totalBytes = sizes.every(Number.isFinite)
            ? sizes.reduce((sum, size) => sum + size, 0)
            : null;

        byId("retention-total-size").textContent =
            formatBytes(totalBytes);

        byId("retention-db-size").textContent =
            formatBytes(data.databaseBytes);

        byId("retention-wal-size").textContent =
            formatBytes(data.walBytes);

        byId("retention-last-run").textContent =
            data.lastRun
                ? new Date(data.lastRun.endedAt)
                    .toLocaleString("de-DE")
                : "Noch nicht ausgeführt";

        renderTables(data);

        const message = byId("retention-message");

        message.className = "export-message";

        if (!data.enabled) {

            message.textContent =
                "Automatische Datenbankbereinigung deaktiviert.";

        } else if (data.validationError) {

            message.textContent = data.validationError;

            message.classList.add("error");

        } else if (data.running) {

            message.textContent =
                "Datenbankbereinigung wird ausgeführt...";

        } else if (!data.lastRun) {

            message.textContent =
                "Warte auf den ersten Bereinigungsdurchlauf...";

        } else {

            const total = data.lastRun.tables.reduce(
                (sum, table) => sum + table.rows,
                0
            );

            const status =
                statusLabels[data.lastRun.status]
                ?? data.lastRun.status;

            const count =
                total.toLocaleString("de-DE");

            message.textContent = data.lastRun.dryRun

                ? `Testlauf: ${count} betroffene Datensätze. ` +
                  `Keine Daten gelöscht. Status: ${status}.`

                : `${count} Datensätze gelöscht. ` +
                  `Status: ${status}.`;

            if (data.lastRun.status === "FAILED") {

                message.classList.add("error");

            } else if (
                data.lastRun.status === "COMPLETED"
            ) {
                message.classList.add("success");
            }
        }
    }

    let loading = false;

    async function loadRetention() {

        if (loading) {
            return;
        }

        loading = true;

        try {

            const response = await fetch(
                "/api/retention",
                {
                    cache: "no-store",
                    signal: AbortSignal.timeout(10000)
                }
            );

            if (!response.ok) {
                throw new Error(
                    `HTTP ${response.status}`
                );
            }

            const data = await response.json();

            renderRetention(data);

        } catch (error) {

            const message = byId("retention-message");

            message.className =
                "export-message error";

            message.textContent =
                `Datenbankstatus nicht verfügbar: ${error.message}`;

            const badge = byId("retention-mode");

            badge.className = "retention-badge error";
            badge.textContent = "Nicht verfügbar";

            console.error(
                "[CNM] Retention:",
                error
            );

        } finally {

            loading = false;
        }
    }

    function initialize() {

        if (!byId("database-management")) {
            return;
        }

        loadRetention();

        setInterval(
            loadRetention,
            5000
        );
    }

    if (document.readyState === "loading") {

        document.addEventListener(
            "DOMContentLoaded",
            initialize
        );

    } else {

        initialize();
    }

})();
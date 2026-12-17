(() => {
    "use strict";

    const byId = id => document.getElementById(id);

    const WINDOW_MS = 10 * 60 * 1000;

    const histories = new Map();

    let latestOverviewAt = 0;
    let uptimeBase = null;
    let uptimeReference = 0;

    const svgNamespace =
        "http://www.w3.org/2000/svg";

    /* ======================================
       Statusdarstellung
       ====================================== */

    function normalizeStatus(value) {

        const status = String(value ?? "unknown")
            .toUpperCase();

        switch (status) {

            case "GOOD":
            case "HEALTHY":
            case "UP":
            case "OK":
                return {
                    state: "good",
                    label: "Funktionsfähig"
                };

            case "PARTIAL":
            case "DEGRADED":
            case "WARNING":
                return {
                    state: "warning",
                    label: "Eingeschränkt"
                };

            case "DOWN":
            case "CRITICAL":
            case "FAILED":
            case "UNREACHABLE":
                return {
                    state: "critical",
                    label: "Gestört"
                };

            case "DISABLED":
                return {
                    state: "disabled",
                    label: "Deaktiviert"
                };

            case "STALE":
                return {
                    state: "unknown",
                    label: "Daten veraltet"
                };

            default:
                return {
                    state: "unknown",
                    label: "Unbekannt"
                };
        }
    }

    function renderGroups(groups) {

        const cards = document.querySelectorAll(
            ".cnm-status-card"
        );

        for (const card of cards) {

            const name = card.dataset.monitorGroup;

            const group = groups.find(item => {

                const groupName = String(
                    item.name ?? ""
                ).trim().toUpperCase();

                return groupName === name ||
                    (
                        name === "HTTPS" &&
                        groupName === "HTTP"
                    );
            });

            const status = normalizeStatus(
                group?.status
            );

            card.dataset.state = status.state;

            card.querySelector(".cnm-group-status")
                .textContent = status.label;
        }
    }

    /* ======================================
       Monitor-Laufzeit
       ====================================== */

    function formatUptime(seconds) {

        const total = Math.max(
            0,
            Math.floor(seconds)
        );

        const days = Math.floor(total / 86400);

        const hours = Math.floor(
            (total % 86400) / 3600
        );

        const minutes = Math.floor(
            (total % 3600) / 60
        );

        const remaining = total % 60;

        const pad = number =>
            String(number).padStart(2, "0");

        const time =
            `${pad(hours)}:${pad(minutes)}:${pad(remaining)}`;

        return days > 0
            ? `${days} T. ${time}`
            : time;
    }

    function renderUptime() {

        const element = byId("cnm-uptime");

        if (!element) {
            return;
        }

        if (uptimeBase === null) {
            element.textContent = "--:--:--";
            return;
        }

        const elapsed =
            (performance.now() - uptimeReference) / 1000;

        element.textContent = formatUptime(
            uptimeBase + elapsed
        );
    }

    async function loadRuntime() {

        try {

            const response = await fetch(
                "/api/runtime",
                {
                    cache: "no-store",
                    signal: AbortSignal.timeout(8000)
                }
            );

            if (!response.ok) {
                throw new Error(
                    `HTTP ${response.status}`
                );
            }

            const runtime = await response.json();

            uptimeBase = runtime.uptimeSeconds;
            uptimeReference = performance.now();

            byId("cnm-runtime-mode").textContent =
                runtime.isWindowsService
                    ? "Windows-Dienst"
                    : "Entwicklungsmodus";

            renderUptime();

        } catch (error) {

            uptimeBase = null;

            byId("cnm-runtime-mode").textContent =
                "Laufzeit nicht verfügbar";

            renderUptime();

            console.warn(
                "[CNM] Laufzeit nicht verfügbar:",
                error
            );
        }
    }

    /* ======================================
       Ping-Messwerte zwischenspeichern
       ====================================== */

    function targetKey(target) {

        return JSON.stringify([
            target.type,
            target.name,
            target.address
        ]);
    }

    function updateTargets(targets, now) {

        const select = byId("cnm-live-target");

        const selected = select.value;

        const pingTargets = targets.filter(target => {

            const type = String(
                target.type ?? ""
            ).toUpperCase();

            return type === "LAN" || type === "WAN";
        });

        const activeKeys = new Set(
            pingTargets.map(targetKey)
        );

        for (const key of histories.keys()) {

            if (!activeKeys.has(key)) {
                histories.delete(key);
            }
        }

        for (const target of pingTargets) {

            const key = targetKey(target);

            const samples = histories.get(key) ?? [];

            const timestamp = Date.parse(
                target.timestamp ?? ""
            );

            const status = normalizeStatus(target.status);

            const latency =
                Number.isFinite(target.responseTimeMs) &&
                target.responseTimeMs >= 0 &&
                status.state !== "critical" &&
                status.state !== "disabled" &&
                String(target.status).toUpperCase() !== "STALE"
                    ? target.responseTimeMs
                    : null;

            const lastSample =
                samples[samples.length - 1];

            if (
                Number.isFinite(timestamp) &&
                timestamp >= now - WINDOW_MS &&
                (
                    !lastSample ||
                    timestamp > lastSample.time
                )
            ) {
                samples.push({
                    time: timestamp,
                    value: latency
                });
            }

            const filtered = samples.filter(
                sample => sample.time >= now - WINDOW_MS
            );

            histories.set(key, filtered);
        }

        const options = pingTargets.map(target => ({
            value: targetKey(target),
            label: `${target.name} (${target.address})`
        }));

        const signature = JSON.stringify(options);

        if (select.dataset.options !== signature) {

            select.replaceChildren();

            for (const option of options) {

                select.add(new Option(
                    option.label,
                    option.value
                ));
            }

            select.dataset.options = signature;

            if (activeKeys.has(selected)) {
                select.value = selected;
            }
        }
    }

    /* ======================================
       Latenz-Kennzahlen
       ====================================== */

    function formatMs(value) {

        if (!Number.isFinite(value)) {
            return "—";
        }

        return `${value.toLocaleString("de-DE", {
            maximumFractionDigits: 1
        })} ms`;
    }

    function renderMetrics(samples, now) {

        const values = samples
            .map(sample => sample.value)
            .filter(Number.isFinite);

        const latest = samples[samples.length - 1];

        const current =
            latest && now - latest.time <= 15000
                ? latest.value
                : null;

        const average = values.length
            ? values.reduce(
                (sum, value) => sum + value, 0
            ) / values.length
            : null;

        const maximum = values.length
            ? Math.max(...values)
            : null;

        byId("cnm-latency-current").textContent =
            formatMs(current);

        byId("cnm-latency-average").textContent =
            formatMs(average);

        byId("cnm-latency-maximum").textContent =
            formatMs(maximum);
    }

    /* ======================================
       SVG-Diagramm
       ====================================== */

    function svgElement(name, attributes = {}) {

        const element = document.createElementNS(
            svgNamespace,
            name
        );

        for (const [key, value] of
            Object.entries(attributes)) {

            element.setAttribute(key, value);
        }

        return element;
    }

    function addText(svg, text, attributes) {

        const element = svgElement(
            "text",
            attributes
        );

        element.textContent = text;

        svg.appendChild(element);
    }

    function renderChart(samples, now) {

        const container = byId("cnm-latency-chart");

        container.replaceChildren();

        const valid = samples.filter(
            sample => Number.isFinite(sample.value)
        );

        if (!valid.length) {

            const message = document.createElement("p");

            message.className = "cnm-live-message";
            message.textContent =
                "Noch keine erfolgreichen Ping-Messwerte.";

            container.appendChild(message);

            return;
        }

        const width = Math.max(
            300,
            Math.floor(container.clientWidth)
        );

        const height = 180;

        const left = 60;
        const right = 18;
        const top = 14;
        const bottom = 35;

        const chartWidth = width - left - right;
        const chartHeight = height - top - bottom;

        const from = Math.max(
            now - WINDOW_MS,
            Math.min(
                samples[0].time - 5000,
                now - 30000
            )
        );

        const maxValue = Math.max(
            10,
            ...valid.map(sample => sample.value)
        );

        const yMax = Math.ceil(maxValue / 10) * 10;

        const getX = time =>
            left + ((time - from) / (now - from)) * chartWidth;

        const getY = value =>
            top + chartHeight -
            (value / yMax) * chartHeight;

        const svg = svgElement("svg", {
            viewBox: `0 0 ${width} ${height}`,
            role: "img",
            "aria-label": "Live-Verlauf der Ping-Latenz"
        });

        /* Horizontale Gitternetzlinien */

        for (let i = 0; i <= 4; i++) {

            const value = yMax * i / 4;

            const y = getY(value);

            svg.appendChild(svgElement("line", {
                x1: left,
                y1: y,
                x2: width - right,
                y2: y,
                stroke: "#334155",
                "stroke-width": 1
            }));

            addText(svg, `${value.toLocaleString("de-DE")} ms`, {
                x: left - 8,
                y: y + 4,
                fill: "#94a3b8",
                "font-size": 11,
                "text-anchor": "end"
            });
        }

        /* Zeitachse */

        for (let i = 0; i <= 4; i++) {

            const timestamp =
                from + (now - from) * i / 4;

            addText(
                svg,
                new Date(timestamp)
                    .toLocaleTimeString("de-DE", {
                        hour: "2-digit",
                        minute: "2-digit",
                        second: "2-digit"
                    }),
                {
                    x: getX(timestamp),
                    y: height - 12,
                    fill: "#94a3b8",
                    "font-size": 10,
                    "text-anchor": i === 4
                        ? "end"
                        : "start"
                }
            );
        }

        /* Messkurve ohne künstliche Verbindungen
           über Messlücken hinweg */

        let path = "";
        let previous = null;

        for (const sample of samples) {

            if (!Number.isFinite(sample.value)) {
                previous = null;
                continue;
            }

            const x = getX(sample.time);
            const y = getY(sample.value);

            const continuous =
                previous &&
                sample.time - previous.time <= 15000;

            path += continuous
                ? ` L ${x} ${y}`
                : ` M ${x} ${y}`;

            const dot = svgElement("circle", {
                cx: x,
                cy: y,
                r: 2,
                fill: "#38bdf8"
            });

            const tooltip = svgElement("title");

            tooltip.textContent =
                `${new Date(sample.time).toLocaleTimeString("de-DE")} – ` +
                formatMs(sample.value);

            dot.appendChild(tooltip);
            svg.appendChild(dot);

            previous = sample;
        }

        svg.appendChild(svgElement("path", {
            d: path,
            fill: "none",
            stroke: "#38bdf8",
            "stroke-width": 2,
            "stroke-linecap": "round",
            "stroke-linejoin": "round"
        }));

        container.appendChild(svg);
    }

    /* ======================================
       Live-Anzeige aktualisieren
       ====================================== */

    function renderLive() {

        const select = byId("cnm-live-target");

        if (!select) {
            return;
        }

        const now = Math.max(
            Date.now(),
            latestOverviewAt
        );

        const samples = (
            histories.get(select.value) ?? []
        ).filter(
            sample => sample.time >= now - WINDOW_MS
        );

        renderMetrics(samples, now);
        renderChart(samples, now);

        const successes = samples.filter(
            sample => Number.isFinite(sample.value)
        ).length;

        const message = byId("cnm-live-message");

        if (!latestOverviewAt ||
            now - latestOverviewAt > 15000) {

            message.textContent =
                "Keine aktuelle Dashboard-Aktualisierung.";

            renderGroups([]);

            return;
        }

        message.textContent =
            `${successes} erfolgreiche beobachtete Messwerte. ` +
            "Live-Verlauf seit Öffnen des Dashboards.";
    }

    function update(data) {

        if (!byId("live-monitor")) {
            return;
        }

        try {

            const timestamp = Date.parse(
                data.timestamp ?? ""
            );

            latestOverviewAt =
                Number.isFinite(timestamp)
                    ? timestamp
                    : Date.now();

            renderGroups(data.groups ?? []);

            updateTargets(
                data.targets ?? [],
                latestOverviewAt
            );

            renderLive();

        } catch (error) {

            console.error(
                "[CNM] Fehler im Live-Dashboard:",
                error
            );
        }
    }

    /* ======================================
       Navigation
       ====================================== */

    function updateNavigation() {

        const hash =
            window.location.hash || "#live-monitor";

        const links = document.querySelectorAll(
            'a[href^="#"]'
        );

        for (const link of links) {

            const href = link.getAttribute("href");

            const active = href === hash;

            link.classList.toggle(
                "cnm-nav-active",
                active
            );

            if (active) {
                link.setAttribute(
                    "aria-current",
                    "location"
                );
            } else {
                link.removeAttribute(
                    "aria-current"
                );
            }
        }
    }

    /* ======================================
       Initialisierung
       ====================================== */

    window.CaritLiveMonitor = {
        update
    };

    function initialize() {

        if (!byId("live-monitor")) {
            return;
        }

        byId("cnm-live-target")
            .addEventListener(
                "change",
                renderLive
            );

        window.addEventListener(
            "hashchange",
            updateNavigation
        );

        updateNavigation();

        loadRuntime();

        setInterval(renderUptime, 1000);
        setInterval(loadRuntime, 60000);
        setInterval(renderLive, 5000);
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
(() => {
    const byId = id => document.getElementById(id);

    const svgNS = "http://www.w3.org/2000/svg";

    let activeRequest = null;

    let requestId = 0;

    function number(value, decimals = 2) {
        if (value === null || value === undefined) {
            return "–";
        }

        return Number(value).toLocaleString("de-DE", {
            maximumFractionDigits: decimals
        });
    }

    function withUnit(value, unit, decimals = 2) {
        if (value === null || value === undefined) {
            return "–";
        }

        return `${number(value, decimals)} ${unit}`;
    }

    function localDate(value) {
        return new Date(value).toLocaleString("de-DE");
    }

    function svgElement(tag, attributes = {}) {
        const node =
            document.createElementNS(svgNS, tag);

        Object.entries(attributes).forEach(
            ([key, value]) => {
                node.setAttribute(key, value);
            }
        );

        return node;
    }

    function addSvgText(svg, text, x, y, options = {}) {
        const element = svgElement("text", {
            x,
            y,
            fill: "#94a3b8",
            "font-size": 12,
            ...options
        });

        element.textContent = text;

        svg.appendChild(element);
    }

    function showMessage(container, message) {
        container.replaceChildren();

        const element = document.createElement("p");

        element.className = "history-message";

        element.textContent = message;

        container.appendChild(element);
    }

    function drawChart(
        containerId,
        data,
        series,
        unit,
        showEvents = false
    ) {
        const container = byId(containerId);

        container.replaceChildren();

        const points = data.points;

        const values = [];

        series.forEach(item => {
            points.forEach(point => {
                const value = point[item.key];

                if (value !== null &&
                    Number.isFinite(value)) {
                    values.push(value);
                }
            });
        });

        if (values.length === 0) {
            showMessage(
                container,
                "Keine geeigneten Messwerte im gewählten Zeitraum."
            );

            return;
        }

        const width = 1000;
        const height = 270;

        const left = 65;
        const right = 25;
        const top = 20;
        const bottom = 40;

        const chartWidth = width - left - right;
        const chartHeight = height - top - bottom;

        let maxValue = Math.max(...values);

        if (unit === "%") {

            maxValue = Math.min(
                100,
                Math.max(
                    10,
                    Math.ceil(maxValue / 10) * 10
                )
            );

        } else {

            maxValue = Math.max(
                4,
                Math.ceil(maxValue / 4) * 4
            );
        }

        const svg = svgElement("svg", {
            viewBox: `0 0 ${width} ${height}`,
            role: "img",
            "aria-label": series
                .map(item => item.label)
                .join(", ")
        });

        const xPosition = index =>
            left +
            (index + 0.5) /
            points.length *
            chartWidth;

        const yPosition = value =>
            top +
            chartHeight -
            (value / maxValue) *
            chartHeight;

        // Horizontale Gitternetzlinien
        for (let i = 0; i <= 4; i++) {

            const value = maxValue * i / 4;
            const y = yPosition(value);

            svg.appendChild(svgElement("line", {
                x1: left,
                x2: width - right,
                y1: y,
                y2: y,
                stroke: "#334155",
                "stroke-width": 1
            }));

            addSvgText(
                svg,
                `${number(value, 1)} ${unit}`,
                left - 12,
                y + 4,
                { "text-anchor": "end" }
            );
        }

        // Zeitachse
        const start = new Date(data.start).getTime();
        const end = new Date(data.end).getTime();

        const longPeriod =
            end - start >= 24 * 3600 * 1000;

        for (let i = 0; i <= 4; i++) {

            const timestamp =
                start + (end - start) * i / 4;

            const date = new Date(timestamp);

            const label = date.toLocaleString(
                "de-DE",
                longPeriod
                    ? {
                        day: "2-digit",
                        month: "2-digit",
                        hour: "2-digit",
                        minute: "2-digit"
                    }
                    : {
                        hour: "2-digit",
                        minute: "2-digit"
                    }
            );

            addSvgText(
                svg,
                label,
                left + chartWidth * i / 4,
                height - 12,
                {
                    "text-anchor":
                        i === 0
                            ? "start"
                            : i === 4
                                ? "end"
                                : "middle"
                }
            );
        }

        // Beginn auffälliger Diagnoseereignisse
        if (showEvents) {
            data.events.forEach(event => {

                const time =
                    new Date(event.startTime).getTime();

                if (time < start || time >= end)
                    return;

                const x = left +
                    (time - start) /
                    (end - start) *
                    chartWidth;

                const marker = svgElement("line", {
                    x1: x,
                    x2: x,
                    y1: top,
                    y2: top + chartHeight,
                    stroke: "#ef4444",
                    "stroke-width": 2,
                    "stroke-dasharray": "4 5",
                    opacity: 0.65
                });

                const tooltip = svgElement("title");

                tooltip.textContent =
                    `${localDate(event.startTime)} – ` +
                    `${event.code}: ${event.description}`;

                marker.appendChild(tooltip);

                svg.appendChild(marker);
            });
        }

        // Datenreihen zeichnen
        series.forEach(item => {

            let path = "";
            let connected = false;

            points.forEach((point, index) => {

                const value = point[item.key];

                if (value === null ||
                    !Number.isFinite(value)) {
                    connected = false;
                    return;
                }

                const x = xPosition(index);
                const y = yPosition(value);

                path +=
                    `${connected ? "L" : "M"} ${x} ${y} `;

                connected = true;
            });

            svg.appendChild(svgElement("path", {
                d: path,
                fill: "none",
                stroke: item.color,
                "stroke-width": 2,
                "stroke-linecap": "round",
                "stroke-linejoin": "round"
            }));

            // Einzelne Messpunkte und Tooltips
            points.forEach((point, index) => {

                const value = point[item.key];

                if (value === null ||
                    !Number.isFinite(value)) {
                    return;
                }

                const circle = svgElement("circle", {
                    cx: xPosition(index),
                    cy: yPosition(value),
                    r: 2.6,
                    fill: item.color
                });

                const tooltip = svgElement("title");

                tooltip.textContent =
                    `${localDate(point.startTime)}\n` +
                    `${item.label}: ${number(value)} ${unit}\n` +
                    `Messungen: ${point.samples}`;

                circle.appendChild(tooltip);

                svg.appendChild(circle);
            });
        });

        container.appendChild(svg);

        // Legende
        const legend = document.createElement("div");

        legend.className = "chart-legend";

        function addLegend(label, color) {
            const item = document.createElement("span");
            item.className = "legend-item";

            const line = document.createElement("span");
            line.className = "legend-color";
            line.style.background = color;

            const text = document.createElement("span");
            text.textContent = label;

            item.append(line, text);

            legend.appendChild(item);
        }

        series.forEach(item =>
            addLegend(item.label, item.color));

        if (showEvents && data.events.length > 0) {
            addLegend("Diagnosebeginn", "#ef4444");
        }

        container.appendChild(legend);
    }

    function renderSummary(data) {

        const summary = data.summary;

        const isPing = data.target.kind === "PING";

        const metrics = [
            {
                name: "Ø Antwortzeit",
                value: withUnit(
                    summary.avgLatencyMs, "ms")
            },
            {
                name: "Minimale Antwortzeit",
                value: withUnit(
                    summary.minLatencyMs, "ms")
            },
            {
                name: "Maximale Antwortzeit",
                value: withUnit(
                    summary.maxLatencyMs, "ms")
            },
            {
                name: "Erfolgsquote",
                value: withUnit(
                    summary.successPercent, "%")
            },
            {
                name: isPing
                    ? "Paketverlust"
                    : "Fehlerquote",

                value: withUnit(
                    summary.lossPercent, "%")
            },
            {
                name: "Messungen",
                value: number(
                    summary.totalSamples, 0)
            },
            {
                name: "Messungsabdeckung (ca.)",
                value: withUnit(
                    summary.coveragePercent, "%"),

                detail:
                    `${number(summary.totalSamples, 0)} / ` +
                    `${number(summary.expectedSamples, 0)} ` +
                    "rechnerisch erwartet"
            }
        ];

        if (isPing) {
            metrics.push({
                name: "Ø Jitter",
                value: withUnit(
                    summary.avgJitterMs, "ms")
            });
        }

        const container = byId("history-metrics");

        container.replaceChildren();

        metrics.forEach(metric => {

            const card =
                document.createElement("article");

            card.className =
                "metric history-metric";

            const name =
                document.createElement("small");

            name.textContent = metric.name;

            const value =
                document.createElement("div");

            value.className = "value";
            value.textContent = metric.value;

            card.append(name, value);

            if (metric.detail) {

                const detail =
                    document.createElement("p");

                detail.textContent = metric.detail;

                card.appendChild(detail);
            }

            container.appendChild(card);
        });
    }

    function renderHistoryEvents(events) {

        const tbody = byId("history-events");

        tbody.replaceChildren();

        if (events.length === 0) {

            const row = document.createElement("tr");

            const cell = document.createElement("td");

            cell.colSpan = 3;

            cell.textContent =
                "Keine auffälligen Diagnosebeginne im Zeitraum.";

            row.appendChild(cell);

            tbody.appendChild(row);

            return;
        }

        events.forEach(event => {

            const row = document.createElement("tr");

            [
                localDate(event.startTime),
                event.code,
                event.description
            ].forEach(value => {

                const cell =
                    document.createElement("td");

                cell.textContent = value;

                row.appendChild(cell);
            });

            tbody.appendChild(row);
        });
    }

    function renderHistory(data) {

        const isPing = data.target.kind === "PING";

        renderSummary(data);

        drawChart(
            "latency-chart",
            data,
            [
                {
                    key: "minLatencyMs",
                    label: "Minimum",
                    color: "#22c55e"
                },
                {
                    key: "avgLatencyMs",
                    label: "Durchschnitt",
                    color: "#60a5fa"
                },
                {
                    key: "maxLatencyMs",
                    label: "Maximum",
                    color: "#f59e0b"
                }
            ],
            "ms",
            true
        );

        byId("loss-heading").textContent =
            isPing ? "Paketverlust" : "Fehlerquote";

        drawChart(
            "loss-chart",
            data,
            [
                {
                    key: "lossPercent",
                    label: isPing
                        ? "Paketverlust"
                        : "Fehlerquote",
                    color: "#ef4444"
                }
            ],
            "%"
        );

        byId("jitter-section").hidden = !isPing;

        if (isPing) {

            drawChart(
                "jitter-chart",
                data,
                [
                    {
                        key: "jitterMs",
                        label: "Jitter",
                        color: "#a78bfa"
                    }
                ],
                "ms"
            );
        }

        renderHistoryEvents(data.events);

        const status = byId("history-status");

        status.className = "";

        status.textContent =
            `${data.target.name} · ` +
            `${localDate(data.start)} bis ` +
            `${localDate(data.end)} · ` +
            `Zeitabschnitt: ${data.bucketSeconds} Sekunden` +
            (data.eventsTruncated
                ? " · Erste 100 Diagnoseereignisse angezeigt"
                : "");
    }

    async function loadHistory() {

        const target = byId("history-target").value;
        const hours = byId("history-period").value;

        if (!target) return;

        if (activeRequest) {
            activeRequest.abort();
        }

        activeRequest = new AbortController();

        const currentId = ++requestId;

        const button = byId("history-refresh");

        button.disabled = true;

        byId("history-status").className = "";

        byId("history-status").textContent =
            "Historische Messwerte werden berechnet...";

        [
            "history-metrics",
            "latency-chart",
            "loss-chart",
            "jitter-chart",
            "history-events"
        ].forEach(id => byId(id).replaceChildren());

        try {

            const params = new URLSearchParams({
                target,
                hours
            });

            const response = await fetch(
                `/api/history?${params}`,
                {
                    cache: "no-store",

                    signal: AbortSignal.any([
                        activeRequest.signal,
                        AbortSignal.timeout(30000)
                    ])
                }
            );

            if (!response.ok) {

                throw new Error(
                    `HTTP ${response.status}`);
            }

            const data = await response.json();

            if (currentId !== requestId)
                return;

            renderHistory(data);

        } catch (error) {

            if (currentId !== requestId)
                return;

            const status = byId("history-status");

            status.className = "history-error";

            status.textContent =
                "Historische Messwerte konnten " +
                "nicht geladen werden.";

            console.error(
                "Historienfehler:", error);

        } finally {

            if (currentId === requestId) {

                button.disabled = false;
            }
        }
    }

    async function initializeHistory() {

        const select = byId("history-target");

        try {

            const response = await fetch(
                "/api/history/targets",
                {
                    cache: "no-store",
                    signal: AbortSignal.timeout(8000)
                }
            );

            if (!response.ok) {

                throw new Error(
                    `HTTP ${response.status}`);
            }

            const targets = await response.json();

            select.replaceChildren();

            targets.forEach(target => {

                const option =
                    document.createElement("option");

                option.value = target.id;

                option.textContent =
                    `${target.name} | ${target.type} | ` +
                    `${target.address}` +
                    (target.query
                        ? ` | ${target.query}`
                        : "");

                select.appendChild(option);
            });

            if (targets.length === 0) {

                byId("history-status").textContent =
                    "Keine aktiven Überwachungsziele.";

                return;
            }

            await loadHistory();

        } catch (error) {

            byId("history-status").textContent =
                "Überwachungsziele konnten nicht geladen werden.";

            console.error(error);
        }
    }

    byId("history-target")
        .addEventListener("change", loadHistory);

    byId("history-period")
        .addEventListener("change", loadHistory);

    byId("history-refresh")
        .addEventListener("click", () => {
            if (byId("history-target").options.length === 0) {
                initializeHistory();
            } else {
                loadHistory();
            }
        });

    initializeHistory();

})();
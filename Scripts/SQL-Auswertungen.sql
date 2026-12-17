-- Jeweils die gewünschte Abfrage markieren und in DB Browser ausführen.

-- Ping: letzte Messwerte
SELECT Id, datetime(Timestamp, 'localtime') AS Uhrzeit,
       TargetName, TargetAddress, IsReachable, LatencyMs
FROM Measurements ORDER BY Id DESC LIMIT 30;

-- Paketverlust und Latenz pro Ziel
SELECT TargetName, TargetAddress,
       COUNT(*) AS Messungen,
       SUM(IsReachable) AS Erfolgreich,
       COUNT(*) - SUM(IsReachable) AS Fehler,
       ROUND(100.0 * (COUNT(*) - SUM(IsReachable)) / COUNT(*), 2) AS PaketverlustProzent,
       MIN(LatencyMs) AS MinimumMs,
       ROUND(AVG(LatencyMs), 2) AS DurchschnittMs,
       MAX(LatencyMs) AS MaximumMs
FROM Measurements GROUP BY TargetName, TargetAddress;

-- Störungen
SELECT Id, TargetName, TargetAddress, IncidentType,
       datetime(StartTime, 'localtime') AS Ausfallbeginn,
       datetime(EndTime, 'localtime') AS Ausfallende,
       ROUND(DurationSeconds, 2) AS DauerSekunden, Status
FROM Incidents ORDER BY StartTime DESC;

-- Qualitätsmesswerte
SELECT datetime(Timestamp, 'localtime') AS Uhrzeit, TargetName,
       TargetType, TotalSamples, FailedSamples,
       ROUND(PacketLossPercent, 2) AS Paketverlust,
       ROUND(MinLatencyMs, 2) AS MinMs,
       ROUND(AvgLatencyMs, 2) AS AvgMs,
       ROUND(MaxLatencyMs, 2) AS MaxMs,
       ROUND(JitterMs, 2) AS Jitter, QualityStatus
FROM QualityMetrics ORDER BY Id DESC LIMIT 30;

-- DNS
SELECT Id, datetime(Timestamp, 'localtime') AS Uhrzeit,
       TargetName, DnsServer, Query, IsSuccessful, ResponseTimeMs,
       ResponseCode, ResolvedAddresses, ErrorMessage
FROM DnsMeasurements ORDER BY Id DESC LIMIT 30;

-- HTTPS (Punkt 12.1 aus Version 0.6.2)
SELECT Id, datetime(Timestamp, 'localtime') AS Uhrzeit,
       TargetName, Url, FinalUrl, IsSuccessful, ResponseTimeMs,
       StatusCode, ExpectedStatusCode, ResultCode, ErrorMessage
FROM HttpMeasurements ORDER BY Id DESC LIMIT 30;

-- HTTPS-Fehler
SELECT datetime(Timestamp, 'localtime') AS Uhrzeit,
       TargetName, Url, ResponseTimeMs, StatusCode,
       ResultCode, ErrorMessage
FROM HttpMeasurements WHERE IsSuccessful = 0 ORDER BY Timestamp DESC;

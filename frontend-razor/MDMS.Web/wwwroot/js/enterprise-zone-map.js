(() => {
    const mapElement = document.getElementById("enterprise-zone-map");
    const dataElement = document.getElementById("enterprise-zone-map-data");
    const statusElement = document.getElementById("enterprise-zone-map-status");
    const drilldownElement = document.getElementById("enterprise-zone-drilldown");
    if (!mapElement || !dataElement || !statusElement) return;

    let mapData;
    try {
        mapData = JSON.parse(dataElement.textContent || "{}");
    } catch {
        statusElement.textContent = "Zone map data could not be read.";
        return;
    }

    const zones = (Array.isArray(mapData.zones) ? mapData.zones : [])
        .filter((zone) => zone.zoneName?.trim().toLocaleLowerCase() !== "a03 test zone");
    const locatedZones = zones.filter((zone) => Number.isFinite(zone.latitude)
        && Number.isFinite(zone.longitude)
        && zone.latitude >= -90 && zone.latitude <= 90
        && zone.longitude >= -180 && zone.longitude <= 180);
    if (locatedZones.length === 0) {
        statusElement.textContent = "No valid zone coordinates are available. Add latitude and longitude to zone records to place map markers.";
        return;
    }

    const googleKey = mapElement.dataset.googleMapsKey?.trim();
    const zoneMetersUrl = mapElement.dataset.zoneMetersUrl?.trim() || "";
    const zoneDetailsBaseUrl = mapElement.dataset.zoneDetailsBaseUrl?.trim() || "";
    const unit = mapData.unit || "kWh";

    const getMeterStatusColor = (status) => {
        switch ((status || "").toLowerCase()) {
            case "active": return "#16a34a";
            case "pending": return "#d97706";
            case "deactivated": return "#dc2626";
            default: return "#64748b";
        }
    };

    let meterFetchController = null;
    let showZoneMarkersOnMap = null;
    let showMeterMarkersOnMap = null;

    const createZonePopup = (zone) => {
        const content = document.createElement("div");
        content.className = "enterprise-map-popup";
        const title = document.createElement("strong");
        title.textContent = zone.zoneName;
        content.append(title);
        [
            `${zone.customerCount} ${zone.customerCount === 1 ? "consumer" : "consumers"}`,
            `${zone.hasConsumptionData ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(zone.currentMonthConsumptionKwh) : "No data"} ${unit} · ${zone.currentPeriodLabel || "Current month"}`,
            `${zone.criticalAlertCount} unresolved critical alerts`,
            zone.location || "",
        ].filter(Boolean).forEach((text) => {
            const line = document.createElement("div");
            line.textContent = text;
            content.append(line);
        });
        return content;
    };

    const createMeterPopup = (meter) => {
        const content = document.createElement("div");
        content.className = "enterprise-map-popup";
        const title = document.createElement("strong");
        title.textContent = `${meter.meterNumber} (${meter.status})`;
        content.append(title);
        [
            meter.ownerName || "",
            meter.address || "No installation address",
            [
                meter.tariffCategory || "",
                meter.lastReading != null
                    ? `${new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(meter.lastReading)} ${unit}`
                    : "",
            ].filter(Boolean).join(" · "),
        ].filter(Boolean).forEach((text) => {
            const line = document.createElement("div");
            line.textContent = text;
            content.append(line);
        });
        return content;
    };

    const closeDrilldown = () => {
        meterFetchController?.abort();
        if (drilldownElement) {
            drilldownElement.hidden = true;
            drilldownElement.replaceChildren();
        }
        showZoneMarkersOnMap?.();
    };

    const renderDrilldownBar = (zone, statusText) => {
        if (!drilldownElement) return null;
        drilldownElement.hidden = false;
        drilldownElement.replaceChildren();

        const wrapper = document.createElement("div");
        wrapper.className = "enterprise-zone-drilldown-card";

        const header = document.createElement("div");
        header.className = "d-flex flex-wrap align-items-center justify-content-between gap-2";

        const titleWrap = document.createElement("div");
        const title = document.createElement("strong");
        title.className = "d-block enterprise-zone-drilldown-title";
        title.textContent = `${zone.zoneName} — Meters`;
        const summary = document.createElement("div");
        summary.className = "stat-hint";
        summary.textContent = `${zone.activeMeterCount} active of ${zone.meterCount} meters${zone.location ? ` · ${zone.location}` : ""}`;
        titleWrap.append(title, summary);

        const actions = document.createElement("div");
        actions.className = "d-flex flex-wrap gap-2";

        const backBtn = document.createElement("button");
        backBtn.type = "button";
        backBtn.className = "button button-secondary button-sm";
        backBtn.textContent = "← Back to all zones";
        backBtn.addEventListener("click", closeDrilldown);
        actions.append(backBtn);

        if (zoneDetailsBaseUrl) {
            const detailLink = document.createElement("a");
            detailLink.className = "button button-secondary button-sm text-decoration-none";
            detailLink.href = `${zoneDetailsBaseUrl}?zoneId=${encodeURIComponent(zone.zoneId)}`;
            detailLink.textContent = "View zone details";
            actions.append(detailLink);
        }

        header.append(titleWrap, actions);

        const legend = document.createElement("div");
        legend.className = "d-flex flex-wrap align-items-center gap-3 mt-2 stat-hint";
        [
            { label: "Active", color: "#16a34a" },
            { label: "Pending", color: "#d97706" },
            { label: "Deactivated", color: "#dc2626" },
        ].forEach((item) => {
            const span = document.createElement("span");
            span.className = "d-inline-flex align-items-center gap-1";
            const dot = document.createElement("span");
            dot.style.width = "10px";
            dot.style.height = "10px";
            dot.style.borderRadius = "999px";
            dot.style.backgroundColor = item.color;
            dot.style.display = "inline-block";
            span.append(dot, document.createTextNode(item.label));
            legend.append(span);
        });

        const statusLine = document.createElement("p");
        statusLine.className = "stat-hint mt-2 mb-0";
        statusLine.textContent = statusText;

        wrapper.append(header, legend, statusLine);
        drilldownElement.append(wrapper);
        return statusLine;
    };

    const openZoneDrilldown = async (zone) => {
        const statusLine = renderDrilldownBar(zone, "Loading meter markers...");
        if (!zoneMetersUrl) return;

        meterFetchController?.abort();
        meterFetchController = new AbortController();

        try {
            const url = new URL(zoneMetersUrl, window.location.origin);
            url.searchParams.set("zoneId", String(zone.zoneId));
            const response = await fetch(url.toString(), {
                headers: { Accept: "application/json" },
                signal: meterFetchController.signal,
                credentials: "same-origin",
            });
            const payload = await response.json();
            if (!response.ok) {
                throw new Error(payload?.message || "Unable to load meters for this zone.");
            }
            const items = Array.isArray(payload.items) ? payload.items : [];
            const locatedMeters = items.filter((m) => Number.isFinite(m.latitude)
                && Number.isFinite(m.longitude)
                && m.latitude >= -90 && m.latitude <= 90
                && m.longitude >= -180 && m.longitude <= 180);

            showMeterMarkersOnMap?.(zone, locatedMeters);

            if (statusLine) {
                if (items.length === 0) {
                    statusLine.textContent = "No meters are assigned to this zone yet.";
                } else if (locatedMeters.length === 0) {
                    statusLine.textContent = `0 of ${items.length} meters have coordinates. Edit meters in Zone Management to place markers on the map.`;
                } else if (locatedMeters.length < items.length) {
                    statusLine.textContent = `Showing ${locatedMeters.length} of ${items.length} meters on the map (${items.length - locatedMeters.length} missing coordinates).`;
                } else {
                    statusLine.textContent = `Showing ${locatedMeters.length} meter ${locatedMeters.length === 1 ? "marker" : "markers"} on the map.`;
                }
            }
        } catch (err) {
            if (err && err.name === "AbortError") return;
            if (statusLine) {
                statusLine.className = "notice notice-error mt-2 mb-0";
                statusLine.textContent = err instanceof Error ? err.message : "Unable to load meters for this zone.";
            }
        }
    };

    const renderGoogleMap = () => {
        const maps = window.google?.maps;
        if (!maps) throw new Error("Google Maps did not initialize.");
        const first = locatedZones[0];
        const map = new maps.Map(mapElement, {
            center: { lat: first.latitude, lng: first.longitude },
            zoom: 7,
            mapTypeControl: false,
            streetViewControl: false,
            clickableIcons: false,
            fullscreenControl: true,
        });
        const infoWindow = new maps.InfoWindow();
        let activeMarkers = [];

        const clearMarkers = () => {
            activeMarkers.forEach((m) => m.setMap(null));
            activeMarkers = [];
        };

        showZoneMarkersOnMap = () => {
            clearMarkers();
            const bounds = new maps.LatLngBounds();
            activeMarkers = locatedZones.map((zone) => {
                const position = { lat: zone.latitude, lng: zone.longitude };
                bounds.extend(position);
                const marker = new maps.Marker({
                    map,
                    position,
                    title: zone.zoneName,
                    icon: { path: maps.SymbolPath.CIRCLE, fillColor: "#dc2626", fillOpacity: 1, strokeColor: "#ffffff", strokeWeight: 2, scale: 8 },
                });
                const showDetails = () => {
                    infoWindow.setContent(createZonePopup({ ...zone, unit: mapData.unit, currentPeriodLabel: mapData.currentPeriodLabel }));
                    infoWindow.open({ map, anchor: marker });
                };
                marker.addListener("mouseover", showDetails);
                marker.addListener("click", () => {
                    showDetails();
                    void openZoneDrilldown(zone);
                });
                return marker;
            });
            if (locatedZones.length === 1) map.setZoom(10);
            else map.fitBounds(bounds);
            statusElement.textContent = `Google Maps · ${locatedZones.length} zones mapped.`;
        };

        showMeterMarkersOnMap = (zone, meters) => {
            clearMarkers();
            if (meters.length === 0) {
                map.setCenter({ lat: zone.latitude, lng: zone.longitude });
                map.setZoom(13);
                return;
            }
            const bounds = new maps.LatLngBounds();
            activeMarkers = meters.map((meter) => {
                const position = { lat: meter.latitude, lng: meter.longitude };
                bounds.extend(position);
                const marker = new maps.Marker({
                    map,
                    position,
                    title: `${meter.meterNumber} (${meter.status})`,
                    icon: {
                        path: maps.SymbolPath.CIRCLE,
                        fillColor: getMeterStatusColor(meter.status),
                        fillOpacity: 1,
                        strokeColor: "#ffffff",
                        strokeWeight: 2,
                        scale: 7,
                    },
                });
                const showMeter = () => {
                    infoWindow.setContent(createMeterPopup(meter));
                    infoWindow.open({ map, anchor: marker });
                };
                marker.addListener("mouseover", showMeter);
                marker.addListener("click", showMeter);
                return marker;
            });
            if (meters.length === 1) {
                map.setCenter({ lat: meters[0].latitude, lng: meters[0].longitude });
                map.setZoom(14);
            } else {
                map.fitBounds(bounds);
            }
        };

        showZoneMarkersOnMap();
    };

    const loadGoogleMap = () => new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(googleKey)}&v=weekly`;
        script.async = true;
        script.onload = resolve;
        script.onerror = () => reject(new Error("Google Maps could not load; switching to the OpenStreetMap fallback."));
        document.head.append(script);
    });

    const loadLeaflet = () => new Promise((resolve, reject) => {
        if (window.L) return resolve(window.L);
        if (!document.querySelector('link[data-mdms-leaflet]')) {
            const stylesheet = document.createElement("link");
            stylesheet.rel = "stylesheet";
            stylesheet.href = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.css";
            stylesheet.dataset.mdmsLeaflet = "true";
            document.head.append(stylesheet);
        }
        const script = document.createElement("script");
        script.src = "https://unpkg.com/leaflet@1.9.4/dist/leaflet.js";
        script.async = true;
        script.onload = () => window.L ? resolve(window.L) : reject(new Error("OpenStreetMap fallback did not initialize."));
        script.onerror = () => reject(new Error("The OpenStreetMap fallback could not be loaded."));
        document.head.append(script);
    });

    const renderOpenStreetMap = async () => {
        try {
            const L = await loadLeaflet();
            const map = L.map(mapElement, { scrollWheelZoom: false });
            L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
                maxZoom: 19,
                attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>',
            }).addTo(map);
            const markerLayer = L.layerGroup().addTo(map);

            showZoneMarkersOnMap = () => {
                markerLayer.clearLayers();
                const bounds = [];
                locatedZones.forEach((zone) => {
                    const position = [zone.latitude, zone.longitude];
                    bounds.push(position);
                    const marker = L.marker(position, {
                        icon: L.divIcon({ className: "enterprise-zone-map-marker-icon", html: '<span class="enterprise-map-marker"></span>', iconSize: [22, 22], iconAnchor: [11, 11] }),
                        title: zone.zoneName,
                    }).addTo(markerLayer);
                    marker.bindPopup(createZonePopup({ ...zone, unit: mapData.unit, currentPeriodLabel: mapData.currentPeriodLabel }));
                    marker.on("mouseover", () => marker.openPopup());
                    marker.on("click", () => {
                        marker.openPopup();
                        void openZoneDrilldown(zone);
                    });
                });
                if (bounds.length === 1) map.setView(bounds[0], 10);
                else map.fitBounds(bounds, { padding: [24, 24] });
            };

            showMeterMarkersOnMap = (zone, meters) => {
                markerLayer.clearLayers();
                if (meters.length === 0) {
                    map.setView([zone.latitude, zone.longitude], 13);
                    return;
                }
                const bounds = [];
                meters.forEach((meter) => {
                    const position = [meter.latitude, meter.longitude];
                    bounds.push(position);
                    const color = getMeterStatusColor(meter.status);
                    const marker = L.marker(position, {
                        icon: L.divIcon({
                            className: "enterprise-zone-map-marker-icon",
                            html: `<span style="display:block;width:14px;height:14px;border-radius:999px;background:${color};border:2px solid #ffffff;box-shadow:0 1px 4px rgba(0,0,0,0.35);"></span>`,
                            iconSize: [14, 14],
                            iconAnchor: [7, 7],
                        }),
                        title: `${meter.meterNumber} (${meter.status})`,
                    }).addTo(markerLayer);
                    marker.bindPopup(createMeterPopup(meter));
                    marker.on("mouseover", () => marker.openPopup());
                    marker.on("click", () => marker.openPopup());
                });
                if (bounds.length === 1) map.setView(bounds[0], 14);
                else map.fitBounds(bounds, { padding: [28, 28] });
            };

            showZoneMarkersOnMap();
            statusElement.textContent = "";
        } catch (error) {
            statusElement.textContent = error instanceof Error ? error.message : "Map providers could not be loaded.";
        }
    };

    if (!googleKey) {
        void renderOpenStreetMap();
    } else {
        void loadGoogleMap().then(renderGoogleMap).catch(() => {
            void renderOpenStreetMap();
        });
    }
})();

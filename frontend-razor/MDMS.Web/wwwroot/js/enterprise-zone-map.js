(() => {
    const mapElement = document.getElementById("enterprise-zone-map");
    const dataElement = document.getElementById("enterprise-zone-map-data");
    const statusElement = document.getElementById("enterprise-zone-map-status");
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
    const createPopup = (zone) => {
        const content = document.createElement("div");
        content.className = "enterprise-map-popup";
        const title = document.createElement("strong");
        title.textContent = zone.zoneName;
        content.append(title);
        [
            `${zone.userCount} users (${zone.customerCount} customers)`,
            `${zone.hasConsumptionData ? new Intl.NumberFormat("en-IN", { maximumFractionDigits: 2 }).format(zone.currentMonthConsumptionKwh) : "No data"} ${zone.unit || "kWh"} · ${zone.currentPeriodLabel || "Current month"}`,
            `${zone.criticalAlertCount} unresolved critical alerts`,
            zone.location || "",
        ].filter(Boolean).forEach((text) => {
            const line = document.createElement("div");
            line.textContent = text;
            content.append(line);
        });
        return content;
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
        const bounds = new maps.LatLngBounds();
        const infoWindow = new maps.InfoWindow();
        locatedZones.forEach((zone) => {
            const position = { lat: zone.latitude, lng: zone.longitude };
            bounds.extend(position);
            const marker = new maps.Marker({
                map,
                position,
                title: zone.zoneName,
                icon: { path: maps.SymbolPath.CIRCLE, fillColor: "#dc2626", fillOpacity: 1, strokeColor: "#ffffff", strokeWeight: 2, scale: 8 },
            });
            const showDetails = () => {
                infoWindow.setContent(createPopup({ ...zone, unit: mapData.unit, currentPeriodLabel: mapData.currentPeriodLabel }));
                infoWindow.open({ map, anchor: marker });
            };
            marker.addListener("mouseover", showDetails);
            marker.addListener("click", showDetails);
        });
        if (locatedZones.length === 1) map.setZoom(10);
        else map.fitBounds(bounds);
        statusElement.textContent = `Google Maps · ${locatedZones.length} zones mapped.`;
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

    const renderOpenStreetMap = async (reason) => {
        try {
            const L = await loadLeaflet();
            const first = locatedZones[0];
            const map = L.map(mapElement, { scrollWheelZoom: false });
            L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
                maxZoom: 19,
                attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>',
            }).addTo(map);
            const bounds = [];
            locatedZones.forEach((zone) => {
                const position = [zone.latitude, zone.longitude];
                bounds.push(position);
                const marker = L.marker(position, {
                    icon: L.divIcon({ className: "enterprise-zone-map-marker-icon", html: '<span class="enterprise-map-marker"></span>', iconSize: [22, 22], iconAnchor: [11, 11] }),
                    title: zone.zoneName,
                }).addTo(map);
                marker.bindPopup(createPopup({ ...zone, unit: mapData.unit, currentPeriodLabel: mapData.currentPeriodLabel }));
                marker.on("mouseover", () => marker.openPopup());
            });
            if (bounds.length === 1) map.setView(bounds[0], 10);
            else map.fitBounds(bounds, { padding: [24, 24] });
            statusElement.textContent = reason
                ? `${reason} Showing OpenStreetMap. Map data © OpenStreetMap contributors.`
                : `Google Maps key not configured. Showing OpenStreetMap · map data © OpenStreetMap contributors.`;
        } catch (error) {
            statusElement.textContent = error instanceof Error ? error.message : "Map providers could not be loaded.";
        }
    };

    if (!googleKey) {
        void renderOpenStreetMap(null);
    } else {
        void loadGoogleMap().then(renderGoogleMap).catch((error) => {
            void renderOpenStreetMap(error instanceof Error ? error.message : "Google Maps could not load.");
        });
    }
})();

self.addEventListener("push", event => {
    event.waitUntil(self.registration.showNotification("Four Fifty ml: blood alert", {
        body: "You have a new alert. Tap to see it.",
        icon: "/images/logo-mark.png",
        badge: "/images/favicon.png",
        tag: "blood-alert",
        renotify: true,
        requireInteraction: true
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil(clients.openWindow("/Dashboard"));
});
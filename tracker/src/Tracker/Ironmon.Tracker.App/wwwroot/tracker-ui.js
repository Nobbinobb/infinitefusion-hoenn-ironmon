const ironmonSpriteFitObservers = new WeakMap();
const ironmonSpriteVisibleBounds = new WeakMap();
const ironmonSettingHelpCloseTimers = new WeakMap();

function ironmonSettingHelpFor(button) {
    return document.getElementById(button.getAttribute("popovertarget"));
}

function ironmonShowSettingHelp(button) {
    const tooltip = ironmonSettingHelpFor(button);
    if (!tooltip) return;
    clearTimeout(ironmonSettingHelpCloseTimers.get(tooltip));
    if (!tooltip.matches(":popover-open")) tooltip.showPopover();
    const anchor = button.getBoundingClientRect();
    const bounds = tooltip.getBoundingClientRect();
    const margin = 12;
    const gap = 6;
    const viewportWidth = document.documentElement.clientWidth;
    const viewportHeight = document.documentElement.clientHeight;
    const left = Math.max(margin, Math.min(anchor.left, viewportWidth - bounds.width - margin));
    const roomBelow = viewportHeight - anchor.bottom - margin;
    const roomAbove = anchor.top - margin;
    const top = roomBelow < bounds.height + gap && roomAbove > roomBelow
        ? anchor.top - bounds.height - gap
        : anchor.bottom + gap;
    tooltip.style.left = left + "px";
    tooltip.style.top = Math.max(margin, Math.min(top, viewportHeight - bounds.height - margin)) + "px";
}

function ironmonHideSettingHelpLater(tooltip) {
    if (!tooltip) return;
    clearTimeout(ironmonSettingHelpCloseTimers.get(tooltip));
    const timer = setTimeout(() => {
        const button = document.querySelector(`[popovertarget="${tooltip.id}"]`);
        if (tooltip.matches(":hover") || button?.matches(":hover") || document.activeElement === button) return;
        if (tooltip.matches(":popover-open")) tooltip.hidePopover();
    }, 120);
    ironmonSettingHelpCloseTimers.set(tooltip, timer);
}

document.addEventListener("pointerover", event => {
    const button = event.target.closest?.(".tracker-base-help-button");
    if (button && !button.contains(event.relatedTarget)) ironmonShowSettingHelp(button);
    const tooltip = event.target.closest?.(".tracker-base-help-tooltip");
    if (tooltip) clearTimeout(ironmonSettingHelpCloseTimers.get(tooltip));
});

document.addEventListener("pointerout", event => {
    const button = event.target.closest?.(".tracker-base-help-button");
    if (button && !button.contains(event.relatedTarget)) ironmonHideSettingHelpLater(ironmonSettingHelpFor(button));
    const tooltip = event.target.closest?.(".tracker-base-help-tooltip");
    if (tooltip && !tooltip.contains(event.relatedTarget)) ironmonHideSettingHelpLater(tooltip);
});

document.addEventListener("focusin", event => {
    const button = event.target.closest?.(".tracker-base-help-button");
    if (button) ironmonShowSettingHelp(button);
});

document.addEventListener("focusout", event => {
    const button = event.target.closest?.(".tracker-base-help-button");
    if (button) ironmonHideSettingHelpLater(ironmonSettingHelpFor(button));
});

function ironmonHideSettingHelp() {
    document.querySelectorAll(".tracker-base-help-tooltip:popover-open").forEach(tooltip => tooltip.hidePopover());
}

document.addEventListener("scroll", event => {
    if (!event.target.closest?.(".tracker-base-help-tooltip")) ironmonHideSettingHelp();
}, true);
window.addEventListener("resize", ironmonHideSettingHelp);

window.ironmonTrackerUi = {
    scrollMoveAccess(element) {
        const content = element?.closest(".research-page, .tracker-base-lookup-content, .tracker-base-archive-content");
        if (content) content.scrollTop = 0;
    },
    scrollLookup(element, key) {
        const content = element?.closest(".tracker-base-lookup-content, .tracker-base-archive-content");
        if (!content) return;
        if (!key) { content.scrollTop = 0; return; }
        const anchor = [...element.querySelectorAll("[data-lookup-anchor]")].find(node => node.dataset.lookupAnchor === key);
        if (anchor) content.scrollTop += anchor.getBoundingClientRect().top - content.getBoundingClientRect().top;
    },
    fitSprite(image) {
        if (!image.complete || !image.naturalWidth || image.src.startsWith("data:image/gif")) return;
        if (!ironmonSpriteFitObservers.has(image)) {
            const observer = new ResizeObserver(() => window.ironmonTrackerUi.fitSprite(image));
            ironmonSpriteFitObservers.set(image, observer);
            observer.observe(image.parentElement);
        }
        const box = image.parentElement;
        if (box.clientWidth <= 4 || box.clientHeight <= 4) return;
        const source = image.currentSrc || image.src;
        let bounds = ironmonSpriteVisibleBounds.get(image);
        if (!bounds || bounds.source !== source) {
            const canvas = document.createElement("canvas");
            canvas.width = image.naturalWidth;
            canvas.height = image.naturalHeight;
            const context = canvas.getContext("2d", { willReadFrequently: true });
            if (!context) return;
            context.drawImage(image, 0, 0);
            const pixels = context.getImageData(0, 0, canvas.width, canvas.height).data;
            let left = canvas.width, top = canvas.height, right = -1, bottom = -1;
            for (let y = 0; y < canvas.height; y++) {
                for (let x = 0; x < canvas.width; x++) {
                    if (pixels[(y * canvas.width + x) * 4 + 3] > 0) {
                        left = Math.min(left, x);
                        top = Math.min(top, y);
                        right = Math.max(right, x);
                        bottom = Math.max(bottom, y);
                    }
                }
            }
            bounds = { source, left, top, width: right - left + 1, height: bottom - top + 1 };
            ironmonSpriteVisibleBounds.set(image, bounds);
        }
        const { left, top, width, height } = bounds;
        if (width <= 0 || height <= 0) return;
        const style = getComputedStyle(box);
        const inset = Number.parseFloat(style.getPropertyValue("--sprite-inset"));
        const padding = Number.isFinite(inset) ? inset : 2;
        const align = style.getPropertyValue("--sprite-align").trim();
        // The three starter rows divide the viewport into fractional tracks.
        // Reading the unrounded CSS size keeps the visible sprite on its baseline.
        const starter = box.matches(".starter-choice-sprite, .starter-preview .pokemon-sprite");
        const boxWidth = starter ? Number.parseFloat(style.width) || box.clientWidth : box.clientWidth;
        const boxHeight = starter ? Number.parseFloat(style.height) || box.clientHeight : box.clientHeight;
        const scale = box.classList.contains("bag-art")
            ? Math.min(boxWidth / image.naturalWidth, boxHeight / image.naturalHeight)
            : Math.min((boxWidth - padding * 2) / width, (boxHeight - padding * 2) / height);
        if (scale <= 0) return;
        const framing = style.getPropertyValue("--sprite-frame").trim();
        const frame = framing === "tight" && CSS.supports("object-view-box", "inset(0px)");
        if (frame) {
            const right = image.naturalWidth - left - width;
            const bottom = image.naturalHeight - top - height;
            image.style.objectViewBox = `inset(${top}px ${right}px ${bottom}px ${left}px)`;
        } else if (image.style.objectViewBox) {
            image.style.removeProperty("object-view-box");
        }
        // Grid thumbnails share a fixed viewport. Let object-fit center trimmed art.
        // Scale padded images about the visible top left so the transparent margins
        // do not introduce a second rounding step on fractional rows.
        const x = (boxWidth - width * scale) / 2;
        const y = (boxHeight - height * scale) * (align === 'bottom' ? 1 : .5);
        if (framing === "contain") {
            const padded = image.naturalWidth !== width || image.naturalHeight !== height;
            Object.assign(image.style, {
                position: "absolute", maxWidth: "none",
                left: (padded ? x : padding) + "px",
                top: (padded ? y : padding) + "px",
                width: (padded ? image.naturalWidth : boxWidth - padding * 2) + "px",
                height: (padded ? image.naturalHeight : boxHeight - padding * 2) + "px",
                transformOrigin: padded ? "0 0" : "",
                transform: padded ? `scale(${scale}) translate(${-left}px,${-top}px)` : "none"
            });
            return;
        }
        Object.assign(image.style, {
            position: "absolute", maxWidth: "none", transform: "none",
            width: (frame ? width : image.naturalWidth) * scale + "px",
            height: (frame ? height : image.naturalHeight) * scale + "px",
            left: (x - (frame ? 0 : left * scale)) + "px",
            top: (y - (frame ? 0 : top * scale)) + "px"
        });
    },
    shouldOpenPickerUp(element, preferredHeight) {
        if (!element) {
            return false;
        }

        const elementBounds = element.getBoundingClientRect();
        let visibleTop = 0;
        let visibleBottom = window.innerHeight;
        let ancestor = element.parentElement;

        while (ancestor && ancestor !== document.body) {
            const style = window.getComputedStyle(ancestor);
            if (/(auto|scroll|hidden|clip)/.test(style.overflowY)) {
                const ancestorBounds = ancestor.getBoundingClientRect();
                visibleTop = Math.max(visibleTop, ancestorBounds.top);
                visibleBottom = Math.min(visibleBottom, ancestorBounds.bottom);
                break;
            }
            ancestor = ancestor.parentElement;
        }

        const margin = 6;
        const roomAbove = Math.max(0, elementBounds.top - visibleTop - margin);
        const roomBelow = Math.max(0, visibleBottom - elementBounds.bottom - margin);
        const requiredRoom = Math.max(40, Number(preferredHeight) || 240);
        return roomBelow < requiredRoom && roomAbove > roomBelow;
    }
};

document.addEventListener("keydown", event => {
    const current = event.target.closest?.(".view-tabs [role=tab], .tracker-base-sprite-tabs button");
    if (!current || event.altKey || event.ctrlKey || event.metaKey || event.defaultPrevented) return;
    const tabs = Array.from(current.parentElement.querySelectorAll("button:enabled"));
    const index = tabs.indexOf(current);
    const next = { ArrowLeft: index - 1, ArrowRight: index + 1, Home: 0, End: tabs.length - 1 }[event.key];
    if (typeof next !== "number" || index < 0) return;
    event.preventDefault();
    const tab = tabs[(next + tabs.length) % tabs.length];
    tab.focus();
    tab.click();
});

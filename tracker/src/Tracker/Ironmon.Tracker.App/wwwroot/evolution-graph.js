(() => {
    const states = new WeakMap();

    function apply(state) {
        state.viewport.style.setProperty("--graph-transform", `translate3d(${state.x}px, ${state.y}px, 0) scale(${state.scale})`);
        const zoomLabel = state.viewport.querySelector("[data-graph-zoom]");
        if (zoomLabel)
            zoomLabel.textContent = `${Math.round(state.scale * 100)}%`;
    }

    function setScale(state, requestedScale, focalX, focalY) {
        const nextScale = Math.min(state.maximumScale, Math.max(Math.min(state.scale, state.minimumScale), requestedScale));
        if (Math.abs(nextScale - state.scale) < 0.001)
            return;

        const ratio = nextScale / state.scale;
        state.x = focalX - ((focalX - state.x) * ratio);
        state.y = focalY - ((focalY - state.y) * ratio);
        state.scale = nextScale;
        apply(state);
    }

    function center(state, resetScale) {
        const width = state.viewport.clientWidth;
        const height = state.viewport.clientHeight;
        if (resetScale)
            state.scale = Math.min(1, Math.max(0.7, (width - 32) / 524));
        const scaledWidth = state.canvasWidth * state.scale;
        const focusedX = (width / 2) - (state.currentCenterX * state.scale);
        state.x = scaledWidth <= width ? (width - scaledWidth) / 2 : Math.min(0, Math.max(width - scaledWidth, focusedX));
        state.y = (height / 2) - (state.currentCenterY * state.scale);
        apply(state);
    }

    function createState(viewport) {
        const state = {
            viewport,
            canvasWidth: 0,
            viewportWidth: viewport.clientWidth,
            viewportHeight: viewport.clientHeight,
            focusId: null,
            focusVisible: false,
            currentCenterX: 0,
            currentCenterY: 0,
            minimumScale: 0.45,
            maximumScale: 2,
            x: 0,
            y: 0,
            scale: 1,
            dragging: false,
            pointerId: null,
            lastX: 0,
            lastY: 0,
            frame: 0
        };
        state.pointerDown = event => {
            if (event.button !== 0 || event.target.closest("button"))
                return;

            state.dragging = true;
            state.pointerId = event.pointerId;
            state.lastX = event.clientX;
            state.lastY = event.clientY;
            viewport.classList.add("dragging");
            viewport.setPointerCapture(event.pointerId);
        };
        state.pointerMove = event => {
            if (!state.dragging || state.pointerId !== event.pointerId)
                return;

            state.x += event.clientX - state.lastX;
            state.y += event.clientY - state.lastY;
            state.lastX = event.clientX;
            state.lastY = event.clientY;
            if (state.frame !== 0)
                return;

            state.frame = requestAnimationFrame(() => {
                state.frame = 0;
                apply(state);
            });
        };
        state.pointerUp = event => {
            if (!state.dragging || state.pointerId !== event.pointerId)
                return;

            state.dragging = false;
            state.pointerId = null;
            viewport.classList.remove("dragging");
            if (viewport.hasPointerCapture(event.pointerId))
                viewport.releasePointerCapture(event.pointerId);
        };
        state.wheel = event => {
            event.preventDefault();
            const bounds = viewport.getBoundingClientRect();
            const focalX = event.clientX - bounds.left;
            const focalY = event.clientY - bounds.top;
            setScale(state, event.deltaY < 0 ? state.scale * 1.16 : state.scale / 1.16, focalX, focalY);
        };
        state.keyDown = event => {
            if (event.altKey || event.ctrlKey || event.metaKey)
                return;
            const step = event.shiftKey ? 120 : 40;
            switch (event.key) {
                case "ArrowUp": state.y += step; break;
                case "ArrowDown": state.y -= step; break;
                case "ArrowLeft": state.x += step; break;
                case "ArrowRight": state.x -= step; break;
                default: return;
            }
            event.preventDefault();
            apply(state);
        };
        viewport.addEventListener("keydown", state.keyDown);
        viewport.addEventListener("pointerdown", state.pointerDown);
        viewport.addEventListener("pointermove", state.pointerMove);
        viewport.addEventListener("pointerup", state.pointerUp);
        viewport.addEventListener("pointercancel", state.pointerUp);
        viewport.addEventListener("wheel", state.wheel, { passive: false });
        state.resize = new ResizeObserver(() => {
            const width = viewport.clientWidth;
            const height = viewport.clientHeight;
            state.x += (width - state.viewportWidth) / 2;
            state.y += (height - state.viewportHeight) / 2;
            state.viewportWidth = width;
            state.viewportHeight = height;
            apply(state);
        });
        state.resize.observe(viewport);
        states.set(viewport, state);
        return state;
    }

    window.ironmonEvolutionGraph = {
        update(viewport, canvasWidth, focusId, currentCenterX, currentCenterY, focusVisible, previousFocusX, previousFocusY, minimumScale, maximumScale, reset) {
            const state = states.get(viewport) ?? createState(viewport);
            const focusChanged = state.focusId !== focusId;
            const anchorX = focusChanged ? previousFocusX : state.focusVisible ? state.currentCenterX : null;
            const anchorY = focusChanged ? previousFocusY : state.focusVisible ? state.currentCenterY : null;
            state.canvasWidth = canvasWidth;
            state.focusId = focusId;
            state.focusVisible = focusVisible;
            state.currentCenterX = currentCenterX;
            state.currentCenterY = currentCenterY;
            state.minimumScale = minimumScale;
            state.maximumScale = maximumScale;
            if (reset) {
                center(state, true);
                return;
            }
            if (!focusVisible)
                return;

            if (anchorX !== null && anchorY !== null) {
                state.x += (anchorX - currentCenterX) * state.scale;
                state.y += (anchorY - currentCenterY) * state.scale;
            }
            const screenX = state.x + currentCenterX * state.scale;
            const screenY = state.y + currentCenterY * state.scale;
            if (focusChanged && (anchorX === null || screenX < 0 || screenX > viewport.clientWidth || screenY < 0 || screenY > viewport.clientHeight))
                center(state, false);
            else
                apply(state);
        },
        zoom(viewport, factor) {
            const state = states.get(viewport);
            if (!state)
                return;

            setScale(state, state.scale * factor, viewport.clientWidth / 2, viewport.clientHeight / 2);
        },
        fit(viewport) {
            const state = states.get(viewport);
            const canvas = viewport.querySelector(".evolution-graph-canvas");
            if (!state || !canvas?.offsetWidth || !canvas.offsetHeight)
                return;

            const controls = viewport.querySelector(".evolution-graph-controls");
            const height = Math.max(1, viewport.clientHeight - (controls?.offsetHeight ?? 0) - 12);
            state.scale = Math.min(state.maximumScale, viewport.clientWidth / canvas.offsetWidth, height / canvas.offsetHeight);
            state.x = (viewport.clientWidth - canvas.offsetWidth * state.scale) / 2;
            state.y = (height - canvas.offsetHeight * state.scale) / 2;
            apply(state);
        },
        reset(viewport, focusX, focusY) {
            const state = states.get(viewport);
            if (!state)
                return;

            state.x = viewport.clientWidth / 2 - focusX * state.scale;
            state.y = viewport.clientHeight / 2 - focusY * state.scale;
            apply(state);
        },
        dispose(viewport) {
            const state = states.get(viewport);
            if (!state)
                return;

            state.viewport.removeEventListener("keydown", state.keyDown);
            state.viewport.removeEventListener("pointerdown", state.pointerDown);
            state.viewport.removeEventListener("pointermove", state.pointerMove);
            state.viewport.removeEventListener("pointerup", state.pointerUp);
            state.viewport.removeEventListener("pointercancel", state.pointerUp);
            state.viewport.removeEventListener("wheel", state.wheel);
            state.resize.disconnect();
            if (state.frame !== 0)
                cancelAnimationFrame(state.frame);
            states.delete(viewport);
        }
    };
})();

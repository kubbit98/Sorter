var dotNetObjRef;
var isListenForRegisterKey = false;
function registerDNF(dotNetObject) {
    dotNetObjRef = dotNetObject;
};
function resetPosition() {
    var zoom = document.getElementById("zoom");
    if (null == zoom) return;
    zoom.style.transform = "translate(0px, 0px) scale(1)"
    loadZoom();
}
function loadZoom() {
    const ourElement = document.getElementById('photoModal');
    // the dialog is recreated after a non-photo file, and the listener itself calls loadZoom,
    // so a missed check made the listeners double on every closing until the browser hung
    if (null != ourElement && !ourElement.dataset.zoomListener) {
        ourElement.dataset.zoomListener = 'true';
        ourElement.addEventListener('hidden.bs.modal', resetPosition);
    }
    var scale = 1,
        // per mouse wheel notch, which scrolls about 100 px
        scaleStep = 1.4,
        minZoom = 1,
        // the most of the photo's own pixels, so even a large photo can be checked for sharpness
        maxPixelZoom = 2,
        // photos smaller than the dialog are already enlarged when fitted, they still can be zoomed in this much
        minMaxZoom = 2,
        panning = false,
        pointX = 0,
        pointY = 0,
        start = { x: 0, y: 0 },
        zoom = document.getElementById("zoom");
    // relative to the photo fitted in the dialog, which the scale is relative to as well
    function maxZoom() {
        var img = zoom.querySelector('img');
        if (!img || !img.naturalWidth || !img.clientWidth) return minMaxZoom;
        return Math.max(minMaxZoom, maxPixelZoom * img.naturalWidth / img.clientWidth);
    }
    // in pixels: Firefox may report lines or pages
    function wheelPixels(e) {
        if (e.deltaMode === 1) return e.deltaY * 33;
        if (e.deltaMode === 2) return e.deltaY * zoom.clientHeight;
        return e.deltaY;
    }
    function setTransform() {
        zoom.style.transform = "translate(" + pointX + "px, " + pointY + "px) scale(" + scale + ")";
    }
    zoom.onmouseleave = function (e) {
        panning = false;
    }
    zoom.onmousedown = function (e) {
        e.preventDefault();
        start = { x: e.clientX - pointX, y: e.clientY - pointY };
        panning = true;
    }
    zoom.onmouseup = function (e) {
        panning = false;
    }
    // the limits are the dialog, not the photo: a small photo can be zoomed in and moved over the whole screen;
    // larger than the dialog it can't uncover the dialog edges, smaller it can't leave the dialog
    function clamp(point, offset, size, area) {
        var scaled = size * scale,
            low = Math.min(0, area - scaled) - offset,
            high = Math.max(0, area - scaled) - offset;
        return Math.min(Math.max(point, low), high);
    }
    function amendStartPoint() {
        if (scale === minZoom) {
            pointX = pointY = 0;
            return;
        }
        var area = zoom.offsetParent;
        pointX = clamp(pointX, zoom.offsetLeft, zoom.clientWidth, area.clientWidth);
        pointY = clamp(pointY, zoom.offsetTop, zoom.clientHeight, area.clientHeight);
    }
    zoom.onmousemove = function (e) {
        e.preventDefault();
        if (!panning) return;
        pointX = (e.clientX - start.x);
        pointY = (e.clientY - start.y);
        amendStartPoint();
        setTransform();
    }
    zoom.onwheel = function (e) {
        e.preventDefault();
        // horizontal scrolling (e.g. on a touchpad) used to zoom out
        if (e.deltaY === 0) return;
        // offsetX is in the coordinates of the already zoomed image, so the cursor is located from the
        // screen; with the origin at 0 0 the box starts at its layout position moved by pointX
        var rect = zoom.getBoundingClientRect(),
            mouseX = e.clientX - rect.left + pointX,
            mouseY = e.clientY - rect.top + pointY,
            xs = (mouseX - pointX) / scale,
            ys = (mouseY - pointY) / scale;
        // by the scrolled distance: a step per event made a touchpad, which sends many small ones, jump to the limit;
        // deltaY is negative when the wheel turns away from the user
        scale = Math.min(maxZoom(), scale * Math.pow(scaleStep, -wheelPixels(e) / 100));
        // zooming back out can leave 1.0000000000000002, which wouldn't count as not zoomed
        if (scale <= minZoom + 1e-9) scale = minZoom;
        pointX = mouseX - xs * scale;
        pointY = mouseY - ys * scale;
        amendStartPoint();
        setTransform();
    }
}
// a player shown after another file type is a new element with the default volume
var mediaVolume = { volume: 1, muted: false };
try {
    var storedVolume = JSON.parse(localStorage.getItem("mediaVolume"));
    if (storedVolume && storedVolume.volume >= 0 && storedVolume.volume <= 1) mediaVolume = storedVolume;
} catch (e) { }
document.addEventListener("volumechange", function (event) {
    mediaVolume = { volume: event.target.volume, muted: event.target.muted };
    try { localStorage.setItem("mediaVolume", JSON.stringify(mediaVolume)); } catch (e) { }
}, true);
document.addEventListener("loadstart", function (event) {
    if (!(event.target instanceof HTMLMediaElement)) return;
    event.target.volume = mediaVolume.volume;
    event.target.muted = !!mediaVolume.muted;
}, true);
function loadVideo() {
    var video = document.getElementById("videoTagId");
    if (null != video) {
        video.load();
    }
}
function loadAudio() {
    var audio = document.getElementById("audioTagId");
    if (null != audio) {
        audio.load();
    }
}
function pauseOrPlayVideo() {
    var video = document.getElementById("videoTagId");
    if (null != video) {
        video.paused ? video.play() : video.pause();
    }
}
function pauseOrPlayAudio() {
    var audio = document.getElementById("audioTagId");
    if (null != audio) {
        audio.paused ? audio.play() : audio.pause();
    }
}
// a removed player kept downloading its file, so the server kept it open; the source elements stay for Blazor,
// which sets the address of the next file on them
function releaseMedia() {
    ["videoTagId", "audioTagId"].forEach(function (id) {
        var media = document.getElementById(id);
        if (null == media) return;
        media.pause();
        media.querySelectorAll("source").forEach(function (source) { source.removeAttribute("src"); });
        media.load();
    });
}
function unLoadVideo() {
    var video = document.getElementById("videoTagId");
    if (null != video) {
        video.pause();
        while (video.firstChild) {
            video.removeChild(video.firstChild);
        }
        video.load();
    }
}
// the circuit is closed on purpose, so the page doesn't reconnect and keep the stopping app busy; after this call
// returns, a closed circuit can't send its answer. A browser closes only a tab opened by a script or the app,
// otherwise the page shows that the app is shut down.
function shutDownPage() {
    setTimeout(function () {
        if (window.Blazor && Blazor.disconnect) Blazor.disconnect();
        window.close();
    });
}
function closeModal(modalId) {
    var element = document.getElementById(modalId);
    if (null != element) {
        var modal = bootstrap.Modal.getOrCreateInstance(element);
        if (null != modal) modal.hide();
    }
}
function openModal(modalId) {
    var element = document.getElementById(modalId);
    if (null != element) {
        var modal = bootstrap.Modal.getOrCreateInstance(element);
        if (null != modal) modal.show();
    }
}
function toggleModal(modalId) {
    var element = document.getElementById(modalId);
    if (null != element) {
        var modal = bootstrap.Modal.getOrCreateInstance(element);
        if (null != modal) {
            if (modal._isShown) {
                modal.hide();
            }
            else {
                modal.show();
                loadZoom();
            }
        }
    }
}
async function setFocusOnElement(elementId) {
    document.getElementById(elementId).focus({ focusVisible: true });
}
var activeButton = null;
// the clicked button is passed explicitly: Safari doesn't focus buttons on click,
// so document.activeElement can't be relied on
function startKeyBindListening(index) {
    if (activeButton) activeButton.className = 'btn btn-primary';
    activeButton = document.querySelector('[data-keybind-index="' + index + '"]');
    isListenForRegisterKey = activeButton != null;
    if (activeButton) activeButton.className = 'btn btn-info';
}
function stopKeyBindListening() {
    if (activeButton) activeButton.className = 'btn btn-primary';
    activeButton = null;
    isListenForRegisterKey = false;
}
function configKeyBindModal() {
    var modal = document.getElementById('keyBindsModal');
    // called on every opening, the listener must be added only once per element
    if (!modal || modal.dataset.keyBindListener) return;
    modal.dataset.keyBindListener = 'true';
    //https://stackoverflow.com/a/49583286
    modal.addEventListener('hide.bs.modal', function (event) {
        if (isListenForRegisterKey) {
            event.preventDefault();
            stopKeyBindListening();
        }
    });
}

window.addEventListener('keydown', function (event) {
    if (event.key == ' ' && document.activeElement.tagName != 'INPUT') {
        event.preventDefault();
        event.stopPropagation();
    }
    // keys pressed before Blazor connects have nowhere to go
    if (!dotNetObjRef) return;
    if (isListenForRegisterKey && activeButton) {
        if (event.key == 'Shift') {
            return;
        }
        else if (event.key == 'Alt' || event.key == 'Control') {
            stopKeyBindListening();
            return;
        }
        dotNetObjRef.invokeMethodAsync('HandleKeyDown', event.key, true, activeButton.title);
        stopKeyBindListening();
    }
    else if (!document.activeElement.hasAttribute('data-prevent-keydown')) {
        dotNetObjRef.invokeMethodAsync('HandleKeyDown', event.key, isListenForRegisterKey, '');
    }
}, true);
window.addEventListener('keyup', function (event) {
    if (event.key == ' ' && (document.activeElement.tagName == 'AUDIO' || document.activeElement.tagName == 'VIDEO')) {
        event.preventDefault();
        event.stopPropagation();
    }
}, true);
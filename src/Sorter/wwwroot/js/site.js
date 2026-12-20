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
        scaleStep = 1.4,
        minZoom = 1,
        maxZoom = 5,
        panning = false,
        pointX = 0,
        pointY = 0,
        start = { x: 0, y: 0 },
        zoom = document.getElementById("zoom");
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
    function amendStartPoint() {
        if (pointX > 0) pointX = 0;
        if (pointY > 0) pointY = 0;
        if (pointX < -zoom.clientWidth * scale + zoom.clientWidth) pointX = -zoom.clientWidth * scale + zoom.clientWidth;
        if (pointY < -zoom.clientHeight * scale + zoom.clientHeight) pointY = -zoom.clientHeight * scale + zoom.clientHeight;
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
        // standard deltaY is negative when the wheel turns away from the user, the old wheelDelta was positive
        if (e.deltaY < 0) {
            scale *= scaleStep
            if (scale >= maxZoom) scale = maxZoom;
        }
        else {
            scale /= scaleStep
            if (scale <= minZoom) scale = 1;
        }
        pointX = mouseX - xs * scale;
        pointY = mouseY - ys * scale;
        amendStartPoint();
        setTransform();
    }
}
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
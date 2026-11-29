const catalogEntrySelector = "[data-catalog-entry]";
const assetContentSelector = `${catalogEntrySelector},img`;
const vanillaControlSelector = "button,[role='button'],[class*='asset-item'],[class*='assetItem']";

interface AvenueAsset {
    id: number;
    selected: boolean;
    images: string[];
}

export function catalogAssetControl(entry: Element) {
    // A grid tile is itself the asset control. A catalog row also has separate action buttons.
    return entry.matches("[aria-label],button,[role='button']") ? entry : entry.firstElementChild;
}

function imagePath(url: string) {
    return url.split(/[?#]/, 1)[0];
}

export function markAvenueSelection(assetsJson: string, selectedClass: string, unselectedClass: string,
    setSelected: (id: number, selected: boolean) => void) {
    const assets = JSON.parse(assetsJson) as AvenueAsset[];
    if (assets.length === 0) return;

    const byId = new Map(assets.map(asset => [asset.id, asset]));
    const byImage = new Map<string, AvenueAsset | null>();
    for (const asset of assets) {
        for (const url of asset.images) {
            const path = imagePath(url);
            const existing = byImage.get(path);
            byImage.set(path, existing === undefined || existing === asset ? asset : null);
        }
    }

    let marked = new Map<Element, AvenueAsset>();
    let frame: number | undefined;

    const refresh = () => {
        frame = undefined;
        const next = new Map<Element, AvenueAsset>();
        document.querySelectorAll(catalogEntrySelector).forEach(entry => {
            const asset = byId.get(Number(entry.getAttribute("data-catalog-entry")));
            const control = catalogAssetControl(entry);
            if (asset && control) next.set(control, asset);
        });

        document.querySelectorAll("img").forEach(img => {
            const source = img.getAttribute("src");
            if (!source || img.closest(catalogEntrySelector)) return;
            const asset = byImage.get(imagePath(source));
            const control = img.closest(vanillaControlSelector);
            if (asset && control) next.set(control, asset);
        });

        for (const [control, asset] of marked) {
            if (next.get(control) !== asset)
                control.classList.remove(asset.selected ? selectedClass : unselectedClass);
        }
        for (const [control, asset] of next)
            control.classList.add(asset.selected ? selectedClass : unselectedClass);

        marked = next;
    };

    const onAssetClick = (event: MouseEvent) => {
        if (!event.ctrlKey || event.button !== 0 || !(event.target instanceof Element)) return;
        const entry = event.target.closest(catalogEntrySelector);
        const control = entry ? catalogAssetControl(entry) : event.target.closest(vanillaControlSelector);
        if (!control?.contains(event.target) ||
            control.matches("[disabled],[aria-disabled='true'],[data-refused='true']")) return;

        const asset = entry ? byId.get(Number(entry.getAttribute("data-catalog-entry"))) : marked.get(control);
        if (!asset) return;

        // The native handler can clear its active prefab when the same tile is clicked again.
        event.preventDefault();
        event.stopImmediatePropagation();
        if (event.type === "click") setSelected(asset.id, !asset.selected);
    };

    refresh();
    document.addEventListener("mousedown", onAssetClick, true);
    document.addEventListener("click", onAssetClick, true);
    const observer = new MutationObserver(changes => {
        if (frame !== undefined) return;
        const assetsChanged = changes.some(change => change.type === "attributes" ||
            [...Array.from(change.addedNodes), ...Array.from(change.removedNodes)].some(node =>
                node instanceof Element && (node.matches(assetContentSelector) ||
                    node.querySelector(assetContentSelector) !== null)));
        if (assetsChanged) frame = window.requestAnimationFrame(refresh);
    });
    observer.observe(document.body, {
        childList: true,
        subtree: true,
        attributes: true,
        attributeFilter: ["src", "data-catalog-entry"]
    });

    return () => {
        document.removeEventListener("mousedown", onAssetClick, true);
        document.removeEventListener("click", onAssetClick, true);
        observer.disconnect();
        if (frame !== undefined) window.cancelAnimationFrame(frame);
        for (const [control, asset] of marked)
            control.classList.remove(asset.selected ? selectedClass : unselectedClass);
    };
}

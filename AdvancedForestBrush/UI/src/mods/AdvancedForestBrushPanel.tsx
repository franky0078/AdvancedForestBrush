import { bindValue, trigger, useValue } from "cs2/api";
import { Portal } from "cs2/ui";
import { useLocalization } from "cs2/l10n";
import classNames from "classnames";
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { createPortal } from "react-dom";
import mod from "../../mod.json";
import forestIcon from "../images/AdvancedForestBrushEditorIcon.svg";
import styles from "./AdvancedForestBrushPanel.module.scss";
import { VanillaComponentResolver } from "./VanillaComponentResolver";
import { catalogAssetControl, markAvenueSelection } from "./AvenueSelectionHighlights";

const visible$ = bindValue<boolean>(mod.id, "IsVisible");
const editorLauncherAvailable$ = bindValue<boolean>(mod.id, "EditorLauncherAvailable", false);
const editorLauncherSelector = [
    '[data-uitag="UITagPrefab:AdvancedForestBrushButton"]',
    '[data-ui-tag="UITagPrefab:AdvancedForestBrushButton"]',
    '[src*="AdvancedForestBrushEditorIcon.svg"]',
    '[style*="AdvancedForestBrushEditorIcon.svg"]',
    '[href*="AdvancedForestBrushEditorIcon.svg"]',
    'button[aria-label="Advanced Forest Brush"]',
    '[role="button"][aria-label="Advanced Forest Brush"]'
].join(",");
const panelVisible$ = bindValue<boolean>(mod.id, "PanelVisible");
const singleTreeAvailable$ = bindValue<boolean>(mod.id, "SingleTreeAvailable", false);
const singleTreeMode$ = bindValue<boolean>(mod.id, "SingleTreeMode", false);
const decorationModeAvailable$ = bindValue<boolean>(mod.id, "DecorationModeAvailable", false);
const decorationMode$ = bindValue<boolean>(mod.id, "DecorationMode", false);
const vegetationProfiles$ = bindValue<string>(mod.id, "VegetationProfiles", "[]");
const activeVegetationProfile$ = bindValue<string>(mod.id, "ActiveVegetationProfile", "");
const vegetationProfileStorageError$ = bindValue<boolean>(mod.id, "VegetationProfileStorageError", false);
const canUpdateVegetationProfile$ = bindValue<boolean>(mod.id, "CanUpdateVegetationProfile", false);
const missingProfileVegetation$ = bindValue<number>(mod.id, "MissingProfileVegetation", 0);
const fillVegetationGaps$ = bindValue<boolean>(mod.id, "FillVegetationGaps", false);
const vegetationSpacing$ = bindValue<number>(mod.id, "VegetationSpacing", 6);
const vegetationPalette$ = bindValue<string>(mod.id, "VegetationPalette");
const vegetationIcons$ = bindValue<string>(mod.id, "VegetationIcons");
const vegetationWeights$ = bindValue<string>(mod.id, "VegetationWeights");
const vegetationPaletteActive$ = bindValue<boolean>(mod.id, "VegetationPaletteActive");
const paletteWindowLayout$ = bindValue<string>(mod.id, "PaletteWindowLayout");
const addableVegetationIndex$ = bindValue<number>(mod.id, "AddableVegetationIndex", 0);
const avenueMode$ = bindValue<boolean>(mod.id, "AvenueMode");
const avenueAvailable$ = bindValue<boolean>(mod.id, "AvenueAvailable");
const avenueSelectionNames$ = bindValue<string>(mod.id, "AvenueSelectionNames", "[]");
const avenueSelectionAssets$ = bindValue<string>(mod.id, "AvenueSelectionAssets", "[]");
const avenueRoadSelected$ = bindValue<boolean>(mod.id, "AvenueRoadSelected");
const avenueCanUndo$ = bindValue<boolean>(mod.id, "AvenueCanUndo");
const avenueBlocked$ = bindValue<boolean>(mod.id, "AvenueBlocked");
const avenuePointCount$ = bindValue<number>(mod.id, "AvenuePointCount");
const avenueSide$ = bindValue<number>(mod.id, "AvenueSide", 0);
const avenueSpacing$ = bindValue<number>(mod.id, "AvenueSpacing", 12);
const avenueOffset$ = bindValue<number>(mod.id, "AvenueOffset", 2);
const avenueJunctionDistance$ = bindValue<number>(mod.id, "AvenueJunctionDistance", 3);
const pathForest$ = bindValue<boolean>(mod.id, "PathForest");
const forestPreview$ = bindValue<number>(mod.id, "ForestPreview");
const roadPreview$ = bindValue<number>(mod.id, "RoadPreview");
const pathCount$ = bindValue<number>(mod.id, "PathCount");
const pathGap$ = bindValue<number>(mod.id, "PathGap");
const pathWidth$ = bindValue<number>(mod.id, "PathWidth");
const pathTransition$ = bindValue<number>(mod.id, "PathTransition");
const pathClearings$ = bindValue<number>(mod.id, "PathClearings");
const pathClearingSize$ = bindValue<number>(mod.id, "PathClearingSize");
const pathSeed$ = bindValue<number>(mod.id, "PathSeed");
const randomVegetationRotation$ = bindValue<boolean>(mod.id, "RandomVegetationRotation");
const randomRotationMin$ = bindValue<number>(mod.id, "RandomRotationMin", 0);
const randomRotationMax$ = bindValue<number>(mod.id, "RandomRotationMax", 360);
const randomRotationChance$ = bindValue<number>(mod.id, "RandomRotationChance", 100);
const density$ = bindValue<number>(mod.id, "Density");
const noiseMode$ = bindValue<number>(mod.id, "NoiseMode");
const noiseScale$ = bindValue<number>(mod.id, "NoiseScale");
const noiseStrength$ = bindValue<number>(mod.id, "NoiseStrength");
const vegetationGrouping$ = bindValue<number>(mod.id, "VegetationGrouping");
const shape$ = bindValue<number>(mod.id, "Shape");
const shapeWidth$ = bindValue<number>(mod.id, "ShapeWidth");
const shapeLength$ = bindValue<number>(mod.id, "ShapeLength");
const circleBrushSize$ = bindValue<number>(mod.id, "CircleBrushSize");
const rotation$ = bindValue<number>(mod.id, "Rotation");
const polygonPointCount$ = bindValue<number>(mod.id, "PolygonPointCount");
const polygonClosed$ = bindValue<boolean>(mod.id, "PolygonClosed");
const anarchyEnabled$ = bindValue<boolean>("Anarchy", "AnarchyEnabled");
const ANARCHY_STANDARD_ICON = "coui://uil/Standard/Anarchy.svg";
const ANARCHY_COLORED_ICON = "coui://uil/Colored/Anarchy.svg";

const TREE_AGE = {
    Sapling: 1,
    Young: 2,
    Mature: 4,
    Elderly: 8,
    Dead: 16
} as const;
const selectedAges$ = bindValue<number>(mod.id, "TreeAgeMask", TREE_AGE.Mature);
const NATURAL_AGE_MASK =
    TREE_AGE.Sapling | TREE_AGE.Young | TREE_AGE.Mature | TREE_AGE.Elderly;

const fire = (name: string, ...args: any[]) => trigger(mod.id, name, ...args);

const observePanelLayout = (panel: HTMLElement, update: () => void) => {
    let frame: number | undefined;
    const schedule = () => {
        if (frame !== undefined) return;
        frame = window.requestAnimationFrame(() => {
            frame = undefined;
            update();
        });
    };
    const observer = new MutationObserver(schedule);
    observer.observe(panel, { childList: true, subtree: true });
    window.addEventListener("resize", schedule);
    return () => {
        observer.disconnect();
        window.removeEventListener("resize", schedule);
        if (frame !== undefined) window.cancelAnimationFrame(frame);
    };
};

type GlyphName =
    | "singleTree"
    | "circle"
    | "square"
    | "rectangle"
    | "polygon"
    | "uniform"
    | "natural"
    | "clusters"
    | "clearings"
    | "edge"
    | "preserveAge"
    | "ageNatural"
    | "sapling"
    | "youngTree"
    | "matureTree"
    | "elderlyTree"
    | "deadTree";

const Glyph = ({ name }: { name: GlyphName }) => {
    const paths: Record<GlyphName, JSX.Element> = {
        singleTree: <path d="M16 4 8 14h4L6 22h8v6h4v-6h8l-6-8h4L16 4Z" />,
        circle: <circle cx="16" cy="16" r="10.5" fill="none" stroke="currentColor" strokeWidth="3" />,
        square: <rect x="6" y="6" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="3" />,
        rectangle: <rect x="3.5" y="8" width="25" height="16" fill="none" stroke="currentColor" strokeWidth="3" />,
        polygon: <path d="M5 23 8 7l12-3 8 9-5 14-12 1Z" fill="none" stroke="currentColor" strokeWidth="3" strokeLinejoin="round" />,
        uniform: <><circle cx="8" cy="8" r="2" /><circle cx="24" cy="8" r="2" /><circle cx="8" cy="24" r="2" /><circle cx="24" cy="24" r="2" /><circle cx="16" cy="16" r="2" /></>,
        natural: <path d="M5 23c5-1 4-8 9-9 3-1 4 2 6 0 2-2 1-5 6-7-1 5 2 7 0 12-3 7-12 9-21 4Zm9-10c-2-5 1-9 5-11 0 5 3 7 0 11Z" />,
        clusters: <><circle cx="10" cy="11" r="5" /><circle cx="20" cy="9" r="4" /><circle cx="22" cy="21" r="6" /><circle cx="9" cy="23" r="3" /></>,
        clearings: <path fillRule="evenodd" d="M16 3a13 13 0 1 0 0 26 13 13 0 0 0 0-26Zm0 7a6 6 0 1 1 0 12 6 6 0 0 1 0-12Z" />,
        edge: <path d="M4 6h5v5H4V6Zm0 15h5v5H4v-5Zm8-8h5v5h-5v-5Zm7-7h5v5h-5V6Zm5 15h5v5h-5v-5Z" />,
        preserveAge: <><rect x="6" y="6" width="7" height="20" rx="1.5" /><rect x="19" y="6" width="7" height="20" rx="1.5" /></>,
        ageNatural: <><path d="M7 25h18M10 23l4-8h-3l5-10 5 10h-3l4 8" fill="none" stroke="currentColor" strokeWidth="2" strokeLinejoin="round" /><circle cx="7" cy="9" r="2" /><circle cx="25" cy="12" r="2.5" /></>,
        sapling: <path d="M16 27V15m0 2c-5 0-8-3-8-7 5 0 8 2 8 7Zm0 3c5 0 8-3 8-7-5 0-8 2-8 7Z" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinejoin="round" />,
        youngTree: <path d="M16 27v-7M8 21l5-8h-3l6-9 6 9h-3l5 8H8Z" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinejoin="round" />,
        matureTree: <path d="M14 27v-8M18 27v-8M7 18c-3-5 1-9 5-9 1-5 8-6 10-1 5 0 7 7 3 10H7Z" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinejoin="round" />,
        elderlyTree: <path d="M13 27l2-10m4 10-2-10M6 17c-3-6 2-10 7-9 2-6 10-5 11 1 5 2 4 8 1 9H7" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinejoin="round" />,
        deadTree: <path d="M16 28V6m0 12L8 10m4 4V8m4 14 8-9m-4 5 5-1M12 28h8" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" />
    };

    return <svg viewBox="0 0 32 32" aria-hidden="true">{paths[name]}</svg>;
};

const Chevron = ({ up }: { up?: boolean }) =>
    <svg viewBox="0 0 24 24" aria-hidden="true">
        <path d={up ? "M5 15 12 8l7 7" : "M5 9l7 7 7-7"} />
    </svg>;

type NumberControlProps = {
    label: string;
    value: number;
    min: number;
    max: number;
    step: number;
    unit: string;
    onChange: (value: number) => void;
    downTooltip: string;
    upTooltip: string;
    tooltipText?: string;
    labelOnlyTooltip?: boolean;
};

const NumberControl = ({
    label,
    value,
    min,
    max,
    step,
    unit,
    onChange,
    downTooltip,
    upTooltip,
    tooltipText,
    labelOnlyTooltip = false
}: NumberControlProps) => {
    const [draft, setDraft] = useState<string | null>(null);
    const clamp = (next: number) => {
        const stepped = step === 0.5 ? Math.round(next * 2) / 2 : next;
        return Math.min(max, Math.max(min, stepped));
    };
    const commit = (text: string) => {
        const next = Number(text.trim());
        setDraft(null);
        if (text.trim() !== "" && Number.isFinite(next)) {
            const bounded = clamp(next);
            if (bounded !== value) onChange(bounded);
        }
    };
    const stepBy = (direction: number) => {
        const typed = draft === null ? NaN : Number(draft);
        const base = draft !== null && draft.trim() !== "" && Number.isFinite(typed)
            ? clamp(typed) : value;
        setDraft(null);
        const next = clamp(base + direction * step);
        if (next !== value) onChange(next);
    };
    const row = (
        <div className={styles.settingRow}>
            <div className={classNames(styles.settingLabel, label.length > 15 && styles.longLabel)}
                title={labelOnlyTooltip ? tooltipText : undefined}>{label}</div>
            <div className={styles.numberControl}>
                <button aria-label={downTooltip} title={labelOnlyTooltip ? undefined : downTooltip} onMouseDown={event => event.preventDefault()} onClick={() => stepBy(-1)}><Chevron /></button>
                <div className={styles.numberValue}>
                    <input
                        type="number"
                        min={min}
                        max={max}
                        step={step}
                        value={draft ?? String(value)}
                        aria-label={label}
                        onFocus={() => setDraft(String(value))}
                        onChange={event => setDraft(event.currentTarget.value)}
                        onBlur={event => { if (draft !== null) commit(event.currentTarget.value); }}
                        onKeyDown={event => {
                            if (event.key === "Enter") event.currentTarget.blur();
                            if (event.key === "Escape") {
                                event.currentTarget.value = String(value);
                                event.currentTarget.blur();
                            }
                        }}
                    />
                    <span>{unit}</span>
                </div>
                <button aria-label={upTooltip} title={labelOnlyTooltip ? undefined : upTooltip} disabled={draft === null && value >= max} onMouseDown={event => event.preventDefault()} onClick={() => stepBy(1)}><Chevron up /></button>
            </div>
        </div>
    );

    if (!tooltipText || labelOnlyTooltip) return row;
    const resolver = VanillaComponentResolver.instance;
    const Tooltip = resolver.Tooltip;
    const theme = resolver.descriptionTooltipTheme;
    return Tooltip
        ? <Tooltip tooltip={<><div className={theme?.title}>{label}</div><div className={theme?.content}>{tooltipText}</div></>}>{row}</Tooltip>
        : row;
};

const VegetationSpacingControl = ({ label, tooltipText, downTooltip, upTooltip }: {
    label: string; tooltipText: string; downTooltip: string; upTooltip: string;
}) => {
    const value = useValue(vegetationSpacing$);
    return <NumberControl label={label} value={value} min={1} max={50} step={1} unit="m"
        downTooltip={downTooltip} upTooltip={upTooltip} tooltipText={tooltipText} labelOnlyTooltip
        onChange={next => fire("SetVegetationSpacing", Math.round(next))} />;
};

const VegetationProfileUpdateButton = ({ activeProfile, label }: {
    activeProfile: string; label: string;
}) => {
    const hasChanges = useValue(canUpdateVegetationProfile$);
    const canUpdate = Boolean(activeProfile) && hasChanges;
    return <button type="button" disabled={!canUpdate}
        className={classNames(!canUpdate && styles.profileUpdateDisabled)}
        onClick={() => {
            if (canUpdate) fire("UpdateVegetationProfile", activeProfile);
        }}>{label}</button>;
};

const VegetationWeightInput = ({ name, label, tooltip, value, onChange }: {
    name: string; label: string; tooltip?: string; value: number; onChange: (value: number) => void;
}) => {
    const [draft, setDraft] = useState<string | null>(null);
    return <label className={styles.vegetationWeight} title={tooltip}>
        <span>{label}</span>
        <input type="number" min={0} max={100} step={1}
            aria-label={`${label}: ${name}`} value={draft ?? String(value)}
            onFocus={() => setDraft(String(value))}
            onChange={event => setDraft(event.currentTarget.value)}
            onBlur={event => {
                const text = event.currentTarget.value.trim();
                const next = Number(text);
                setDraft(null);
                if (text !== "" && Number.isFinite(next)) onChange(Math.max(0, Math.min(100, Math.round(next))));
            }}
            onKeyDown={event => {
                if (event.key === "Enter") event.currentTarget.blur();
                if (event.key === "Escape") {
                    event.currentTarget.value = String(value);
                    event.currentTarget.blur();
                }
                event.stopPropagation();
            }}
        />
    </label>;
};

const VegetationIcon = ({ src }: { src: string }) => {
    const [failedSrc, setFailedSrc] = useState<string | null>(null);
    return <span className={styles.vegetationIcon} aria-hidden="true">
        {src && failedSrc !== src ? <img src={src} alt="" onError={() => setFailedSrc(src)} /> : (
            <svg viewBox="0 0 24 24"><path d="M12 2 5 11h3l-4 6h7v5h2v-5h7l-4-6h3L12 2Z" /></svg>
        )}
    </span>;
};

export const AdvancedForestBrushPanel = ({ editor = false }: { editor?: boolean }) => {
    const { translate } = useLocalization();
    const visible = useValue(visible$);
    const panelVisible = useValue(panelVisible$);
    const nativeEditorLauncher = useValue(editorLauncherAvailable$) && editor;
    const profileNamesJson = useValue(vegetationProfiles$);
    const activeVegetationProfile = useValue(activeVegetationProfile$);
    const vegetationProfileStorageError = useValue(vegetationProfileStorageError$);
    const missingProfileVegetation = useValue(missingProfileVegetation$);
    const fillVegetationGaps = useValue(fillVegetationGaps$);
    const [profileRow, setProfileRow] = useState<"saved" | "new" | null>(null);
    const [profileDropdownOpen, setProfileDropdownOpen] = useState(false);
    const profileToggleRef = useRef<HTMLButtonElement | null>(null);
    const profileDropdownRef = useRef<HTMLDivElement | null>(null);
    useEffect(() => {
        if (!profileDropdownOpen) return;

        const closeOutside = (event: MouseEvent) => {
            if (event.target instanceof Node && !profileToggleRef.current?.contains(event.target) &&
                !profileDropdownRef.current?.contains(event.target)) setProfileDropdownOpen(false);
        };
        const closeOnEscape = (event: KeyboardEvent) => {
            if (event.key !== "Escape") return;
            event.stopPropagation();
            setProfileDropdownOpen(false);
            profileToggleRef.current?.focus();
        };
        document.addEventListener("mousedown", closeOutside, true);
        document.addEventListener("keydown", closeOnEscape, true);
        return () => {
            document.removeEventListener("mousedown", closeOutside, true);
            document.removeEventListener("keydown", closeOnEscape, true);
        };
    }, [profileDropdownOpen]);

    const [profileDraft, setProfileDraft] = useState("");
    const pendingProfile = useRef<string | null>(null);
    useEffect(() => {
        if (pendingProfile.current !== null && activeVegetationProfile === pendingProfile.current) {
            pendingProfile.current = null;
            setProfileRow(null);
            setProfileDraft("");
        }
    }, [activeVegetationProfile]);
    const profileName = profileDraft.trim();
    const profileNames = useMemo(() => {
        try {
            const parsed = JSON.parse(profileNamesJson || "[]");
            return Array.isArray(parsed) ? parsed.filter((item): item is string => typeof item === "string") : [];
        } catch { return []; }
    }, [profileNamesJson]);
    const profileNameTaken = profileNames.includes(profileName);
    const toggleProfileRow = (row: "saved" | "new") => {
        pendingProfile.current = null;
        setProfileDraft("");
        setProfileDropdownOpen(false);
        setProfileRow(profileRow === row ? null : row);
    };
    const vegetationPaletteJson = useValue(vegetationPalette$);
    const vegetationIconsJson = useValue(vegetationIcons$);
    const vegetationIcons = useMemo(() => {
        try {
            const parsed = JSON.parse(vegetationIconsJson || "[]");
            return Array.isArray(parsed) ? parsed.map(item => typeof item === "string" ? item : "") : [];
        } catch { return []; }
    }, [vegetationIconsJson]);
    const vegetationWeightsJson = useValue(vegetationWeights$);
    const vegetationWeights = useMemo(() => {
        try {
            const parsed = JSON.parse(vegetationWeightsJson || "[]");
            return Array.isArray(parsed) ? parsed as number[] : [];
        } catch { return []; }
    }, [vegetationWeightsJson]);
    const vegetationPaletteActive = useValue(vegetationPaletteActive$);
    const paletteWindowLayout = useValue(paletteWindowLayout$);
    const addableVegetationIndex = useValue(addableVegetationIndex$);
    const vegetationPalette = useMemo(() => {
        try {
            const parsed = JSON.parse(vegetationPaletteJson || "[]");
            return Array.isArray(parsed) ? parsed.filter((item): item is string => typeof item === "string") : [];
        } catch { return []; }
    }, [vegetationPaletteJson]);
    const singleTreeAvailable = useValue(singleTreeAvailable$);
    const singleTree = useValue(singleTreeMode$);
    const avenue = useValue(avenueMode$);
    const avenueAvailable = useValue(avenueAvailable$);
    const avenueSelectionNames = useValue(avenueSelectionNames$);
    const avenueSelectionAssets = useValue(avenueSelectionAssets$);
    useEffect(() => {
        if (!visible || !panelVisible || !avenue || vegetationPaletteActive) return;
        return markAvenueSelection(avenueSelectionAssets, styles.avenueAssetSelected, styles.avenueAssetUnselected,
            (id, selected) => fire("SetAvenueAssetSelected", id, selected));
    }, [visible, panelVisible, avenue, vegetationPaletteActive, avenueSelectionAssets]);
    const avenueRoadSelected = useValue(avenueRoadSelected$);
    const avenueCanUndo = useValue(avenueCanUndo$);
    const avenueBlocked = useValue(avenueBlocked$);
    const avenuePointCount = useValue(avenuePointCount$);
    const avenueSide = useValue(avenueSide$);
    const avenueSpacing = useValue(avenueSpacing$);
    const avenueOffset = useValue(avenueOffset$);
    const avenueJunctionDistance = useValue(avenueJunctionDistance$);
    const pathForest = useValue(pathForest$) && !singleTree && !avenue;
    useEffect(() => {
        if (!panelVisible || !vegetationPaletteActive || singleTree) setProfileDropdownOpen(false);
    }, [panelVisible, vegetationPaletteActive, singleTree]);
    const forestPreview = useValue(forestPreview$);
    const roadPreview = useValue(roadPreview$);
    const [previewOptionsOpen, setPreviewOptionsOpen] = useState(false);
    const previewOptionsRef = useRef<HTMLDivElement | null>(null);
    const previewMenuRef = useRef<HTMLDivElement | null>(null);
    const [previewMenuPosition, setPreviewMenuPosition] = useState({ left: 0, top: 0 });
    useEffect(() => setPreviewOptionsOpen(false), [visible, panelVisible, pathForest, singleTree, avenue]);
    useEffect(() => {
        if (!previewOptionsOpen) return;
        const closeOutside = (event: MouseEvent) => {
            if (event.target instanceof Node && !previewOptionsRef.current?.contains(event.target) &&
                !previewMenuRef.current?.contains(event.target))
                setPreviewOptionsOpen(false);
        };
        const closeOnEscape = (event: KeyboardEvent) => {
            if (event.key === "Escape") {
                event.stopPropagation();
                setPreviewOptionsOpen(false);
            }
        };
        document.addEventListener("mousedown", closeOutside, true);
        document.addEventListener("keydown", closeOnEscape, true);
        return () => {
            document.removeEventListener("mousedown", closeOutside, true);
            document.removeEventListener("keydown", closeOnEscape, true);
        };
    }, [previewOptionsOpen]);
    const pathCount = useValue(pathCount$);
    const pathGap = useValue(pathGap$);
    const pathWidth = useValue(pathWidth$);
    const pathTransition = useValue(pathTransition$);
    const pathClearings = useValue(pathClearings$);
    const pathClearingSize = useValue(pathClearingSize$);
    const pathSeed = useValue(pathSeed$);
    const density = useValue(density$);
    const noiseMode = useValue(noiseMode$);
    const noiseScale = useValue(noiseScale$);
    const noiseStrength = useValue(noiseStrength$);
    const vegetationGrouping = useValue(vegetationGrouping$);
    const selectedAges = useValue(selectedAges$);
    const anarchyEnabled = useValue(anarchyEnabled$) === true;
    const [loadedAnarchyIcon, setLoadedAnarchyIcon] = useState<string | null>(null);
    const [failedAnarchyIcon, setFailedAnarchyIcon] = useState<string | null>(null);
    const randomVegetationRotation = useValue(randomVegetationRotation$);
    const randomRotationMin = useValue(randomRotationMin$);
    const randomRotationMax = useValue(randomRotationMax$);
    const randomRotationChance = useValue(randomRotationChance$);
    const decorationModeAvailable = useValue(decorationModeAvailable$) === true;
    const preserveAge = useValue(decorationMode$) === true;
    const shape = useValue(shape$);
    const shapeWidth = useValue(shapeWidth$);
    const shapeLength = useValue(shapeLength$);
    const circleBrushSize = useValue(circleBrushSize$);
    const rotation = useValue(rotation$);
    const polygonPointCount = useValue(polygonPointCount$);
    const polygonClosed = useValue(polygonClosed$);
    const loc = (key: string, fallback: string) =>
        translate(`AdvancedForestBrush.UI.${key}`, fallback) ?? fallback;
    const avenueTrees = useMemo(() => {
        try {
            const parsed = JSON.parse(avenueSelectionNames || "[]");
            return Array.isArray(parsed) ? parsed.filter((item): item is string => typeof item === "string") : [];
        } catch { return []; }
    }, [avenueSelectionNames]);
    const avenueTreeNames = avenueTrees.map(name => translate(`Assets.NAME[${name}]`, name) ?? name);
    const toolModeTitle =
        translate("Toolbar.TOOL_MODE_TITLE", "Tool Mode") ?? "Tool Mode";
    const brushSizeTitle = translate("Toolbar.BRUSH_SIZE", "Brush Size") ?? "Brush Size";
    const brushStrengthTitle = translate("Toolbar.BRUSH_STRENGTH", "Brush Strength") ?? "Brush Strength";

    const t = {
        preview: loc("Preview", "Preview"),
        previewOptions: loc("PreviewOptions", "Preview and rotation options"),
        forestPreview: loc("ForestPreview", "Normal planting"),
        roadPreview: loc("RoadPreview", "Road mode"),
        previewLegacy: loc("PreviewLegacy", "Legacy"),
        previewNormal: loc("PreviewNormal", "Normal"),
        previewDetail: loc("PreviewDetail", "Detail"),
        previewDetailBeta: loc("PreviewDetailBeta", "Detail"),
        previewLegacyTip: loc("PreviewLegacyTip", "Brush outline without density patterns or road cutouts. Lowest preview cost."),
        previewNormalTip: loc("PreviewNormalTip", "Road-aware area without noise or clearings. Recalculated when moving."),
        previewDetailTip: loc("PreviewDetailTip", "Cached density patterns and clearings. Road mode also updates the road mask and may slightly reduce FPS."),
        avenue: loc("Avenue", "Avenue"),
        avenueBoth: loc("AvenueBoth", "Both sides"),
        avenueLeft: loc("AvenueLeft", "Left"),
        avenueRight: loc("AvenueRight", "Right"),
        avenueSpacing: loc("AvenueSpacing", "Plant spacing"),
        avenueOffset: loc("AvenueOffset", "Road edge"),
        avenueOffsetTip: loc("AvenueOffsetTip", "Minimum distance from the road edge. Wide plants are placed slightly farther out to avoid overlap."),
        avenueJunctionDistance: loc("AvenueJunctionDistance", "Junction gap"),
        avenueJunctionDistanceTip: loc("AvenueJunctionDistanceTip", "Extra space before and after a junction, measured from the end of the junction area."),
        avenueSelect: loc("AvenueSelect", "Click a ground-level road segment."),
        avenueReady: loc("AvenueReady", "Ctrl-click to add or remove segments. Click or choose Plant to confirm. Esc cancels."),
        avenueEmpty: loc("AvenueEmpty", "No free planting positions on the selected roads."),
        avenueBlocked: loc("AvenueBlocked", "The game blocked this planting. Change the spacing or road offset, then try again."),
        avenuePlant: loc("AvenuePlant", "Plant"),
        avenueUndo: loc("AvenueUndo", "Undo avenue"),
        pathForest: loc("PathForest", "Forest along paths"),
        pathForestHint: loc("PathForestHint", "Paint around existing ground-level roads and paths with the selected shape. Enable the detailed forest preview in Options if desired. Right-click erases vegetation."),
        pathGap: loc("PathGap", "Free verge"),
        pathWidth: loc("PathWidth", "Forest width"),
        pathTransition: loc("PathTransition", "Transition"),
        pathClearings: loc("PathClearings", "Clearings"),
        pathClearingSize: loc("PathClearingSize", "Clearing size"),
        pathSeed: loc("PathSeed", "Seed"),
        pathReroll: loc("PathReroll", "Reroll"),
        pathNone: loc("PathNone", "No ground-level roads or paths nearby."),
        pathDetected: loc("PathDetected", "Nearby road/path segments"),
        pathGapTip: loc("PathGapTip", "Free distance from the road or path edge to tree positions. Increase it for trees with wide crowns."),
        pathWidthTip: loc("PathWidthTip", "Maximum forest extent beyond the free verge, on both sides of each road or path."),
        pathTransitionTip: loc("PathTransitionTip", "Gradual density increase at the verge and decrease at the outer forest edge."),
        pathClearingsTip: loc("PathClearingsTip", "Strength of the clearing pattern; not an exact percentage of empty land. 0 disables clearings."),
        pathClearingSizeTip: loc("PathClearingSizeTip", "Approximate scale of connected clearings in metres."),
        pathSeedTip: loc("PathSeedTip", "Keeps the density and clearing pattern fixed relative to the brush. Changing the seed affects new placements only."),
        title: loc("Title", "Advanced Forest Brush"),
        open: loc("Open", "Open Advanced Forest Brush"),
        close: loc("Close", "Close Advanced Forest Brush"),
        back: loc("Back", "Back"),
        anarchy: loc("Anarchy", "Anarchy"),
        anarchyTip: loc("AnarchyTooltip", "Toggles the Anarchy mod for brush placement. Requires Anarchy to be installed."),
        shape: loc("Shape", "Shape"),
        singleTree: loc("SingleTree", "Single plant"),
        singleTreeTip: loc("SingleTreeTooltip", "Place one tree or bush per click. Right-click to rotate by 45°, or hold the right mouse button and drag horizontally for fine rotation."),
        circle: loc("Circle", "Circle"),
        circleTip: loc("CircleTooltip", "Normal round brush."),
        square: loc("Square", "Square"),
        squareTip: loc("SquareTooltip", "Square brush. Hold Ctrl and the right mouse button, then move horizontally to rotate. Right-click erases vegetation."),
        rectangle: loc("Rectangle", "Rectangle"),
        rectangleTip: loc("RectangleTooltip", "Rectangular brush with separate width and length. Hold Ctrl and right-drag to rotate."),
        polygon: loc("Polygon", "Multipoint polygon"),
        polygonTip: loc("PolygonTooltip", "Left-click to set points; Backspace removes the last point. Click the first point or double-click to close. Hold Ctrl and right-drag to rotate the closed polygon. Right-click erases vegetation."),
        brushSize: loc("BrushSize", "Brush size"),
        size: loc("Size", "Size"),
        width: loc("Width", "Width"),
        length: loc("Length", "Length"),
        rotation: loc("Rotation", "Rotation"),
        density: loc("Density", "Density"),
        distribution: loc("Distribution", "Distribution"),
        vegetation: loc("VegetationPalette", "Vegetation List"),
        openVegetation: loc("OpenVegetationPalette", "Vegetation List"),
        closeVegetation: loc("CloseVegetationPalette", "Game selection"),
        addVegetation: loc("AddVegetation", "Add current plant"),
        clearVegetation: loc("ClearVegetation", "Clear list"),
        removeVegetation: loc("RemoveVegetation", "Remove"),
        vegetationWeight: loc("VegetationWeight", "Frequency"),
        vegetationWeightTip: loc("VegetationWeightTooltip", "Relative selection weight (0–100). Higher values select this plant more often. 0 disables it. Values do not need to add up to 100. If all values are 0, nothing is placed."),
        vegetationHint: loc("VegetationHint", "Use the configured click shortcut in the vegetation bar or select a plant and click Add current plant."),
        profiles: loc("Profiles", "Profiles"),
        newProfile: loc("NewProfile", "New profile"),
        selectProfile: loc("SelectProfile", "Select profile"),
        profileStorageError: loc("ProfileStorageError", "Could not read or save profiles. See the mod log."),
        profileNameTaken: loc("ProfileNameTaken", "A profile with this name already exists."),
        profileName: loc("ProfileName", "Profile name"),
        saveProfile: loc("SaveProfile", "Save profile"),
        updateProfile: loc("UpdateProfile", "Update profile"),
        deleteProfile: loc("DeleteProfile", "Delete profile"),
        missingProfilePlants: loc("MissingProfilePlants", "Unavailable plants were skipped."),
        noProfilePlants: loc("NoProfilePlants", "None of the plants in this profile are available. The current list was kept."),
        fillGaps: loc("FillVegetationGaps", "Fill gaps"),
        fillGapsTip: loc("FillVegetationGapsTooltip", "New plants keep the minimum distance from existing vegetation and from each other."),
        spacing: loc("VegetationSpacing", "Minimum spacing"),
        spacingTip: loc("VegetationSpacingTooltip", "Horizontal distance between plant positions. The brush preview shows the selected area."),
        resizeVegetation: loc("ResizeVegetationPalette", "Resize Vegetation List"),
        randomRotation: loc("RandomVegetationRotation", "Random rotation"),
        randomRotationTip: loc("RandomVegetationRotationTooltip", "Rotates newly placed vegetation within the selected angle range."),
        randomRotationMin: loc("RandomRotationMin", "Minimum angle"),
        randomRotationMax: loc("RandomRotationMax", "Maximum angle"),
        randomRotationChance: loc("RandomRotationChance", "Rotation chance"),
        randomRotationChanceTip: loc("RandomRotationChanceTooltip", "At 0%, random rotation is off. At 100%, every new plant gets a random angle."),
        vegetationGrouping: loc("VegetationGrouping", "Vegetation grouping"),
        vegetationGroupingTip: loc("VegetationGroupingTooltip", "Groups the selected vegetation into patches. Stronger grouping leaves fewer trees; adjust density if needed."),
        groupingLevels: [loc("GroupingOff", "Off"), loc("GroupingWeak", "Weak"), loc("GroupingMedium", "Medium"), loc("GroupingStrong", "Strong")],
        noiseSize: loc("NoiseSize", "Noise size"),
        noiseSizeTip: loc("NoiseSizeTooltip", "Controls the size of the noise pattern."),
        irregularity: loc("Irregularity", "Irregularity"),
        irregularityTip: loc("IrregularityTooltip", "Controls how strongly fine random details alter the base distribution."),
        treeAge: loc("TreeAge", "Tree age"),
        preserveAge: loc("PreserveAge", "Preserve age"),
        preserveAgeTip: loc("PreserveAgeTooltip", "Prevents newly placed trees from continuing to age and grow."),
        naturalAge: loc("NaturalAge", "Natural mix"),
        naturalAgeTip: loc("NaturalAgeTooltip", "Natural mixture of saplings, young, mature and old trees."),
        sapling: loc("Sapling", "Sapling"),
        saplingTip: loc("SaplingTooltip", "Places trees in the sapling growth phase."),
        youngTree: loc("YoungTree", "Young"),
        youngTreeTip: loc("YoungTreeTooltip", "Places young trees."),
        matureTree: loc("MatureTree", "Mature"),
        matureTreeTip: loc("MatureTreeTooltip", "Places mature trees."),
        elderlyTree: loc("ElderlyTree", "Old"),
        elderlyTreeTip: loc("ElderlyTreeTooltip", "Places old trees."),
        deadTree: loc("DeadTree", "Dead"),
        deadTreeTip: loc("DeadTreeTooltip", "Places dead trees."),
        moveEditorPanel: loc("MoveEditorPanel", "Drag to move the window"),
        minus: loc("Decrease", "Decrease value"),
        plus: loc("Increase", "Increase value"),
        polygonDrawing: loc("PolygonDrawing", "Drawing"),
        polygonReady: loc("PolygonReady", "Ready"),
        polygonPoints: loc("PolygonPoints", "points"),
        polygonReset: loc("PolygonReset", "Reset polygon"),
        modes: [
            [loc("Uniform", "Uniform"), loc("UniformTooltip", "Even distribution without noise.")],
            [loc("Natural", "Natural"), loc("NaturalTooltip", "Soft, natural density variation.")],
            [loc("Clusters", "Clusters"), loc("ClustersTooltip", "Vegetation in distinct clusters.")],
            [loc("Clearings", "Clearings"), loc("ClearingsTooltip", "Open spaces inside the forest.")],
            [loc("ForestEdge", "Forest edge"), loc("ForestEdgeTooltip", "Denser transitions and forest edges.")]
        ]
    };

    const [target, setTarget] = useState<HTMLElement | null>(null);
    const [dockPosition, setDockPosition] = useState({ left: 80, bottom: 70 });
    const [editorPosition, setEditorPosition] = useState<{ left: number; bottom: number } | null>(null);
    const panelRef = useRef<HTMLDivElement | null>(null);
    const editorDrag = useRef<{ x: number; y: number } | null>(null);
    const panelPosition = editor ? editorPosition : dockPosition;

    const clampEditorPosition = (left: number, bottom: number, rect: DOMRect) => ({
        left: Math.max(0, Math.min(left, window.innerWidth - rect.width)),
        bottom: Math.max(0, Math.min(bottom, window.innerHeight - rect.height))
    });

    useLayoutEffect(() => {
        const panel = panelRef.current;
        if (!editor || !panelVisible || !panel) return;

        const keepInView = () => {
            const rect = panel.getBoundingClientRect();
            const bottom = window.innerHeight - rect.bottom;
            const next = clampEditorPosition(rect.left, bottom, rect);
            if (next.left !== rect.left || next.bottom !== bottom) setEditorPosition(next);
        };
        keepInView();
        return observePanelLayout(panel, keepInView);
    }, [editor, panelVisible]);

    useEffect(() => {
        if (!editor || !panelVisible) return;

        const move = (event: MouseEvent) => {
            const drag = editorDrag.current;
            const rect = panelRef.current?.getBoundingClientRect();
            if (!drag || !rect) return;
            setEditorPosition(clampEditorPosition(
                event.clientX - drag.x, window.innerHeight - event.clientY + drag.y, rect));
        };
        const end = (event?: MouseEvent) => {
            if (event && event.button !== 0) return;
            if (!editorDrag.current) return;
            editorDrag.current = null;
            const inside = event?.target instanceof Node && panelRef.current?.contains(event.target);
            fire("SetPointerOverUI", Boolean(inside));
        };
        const blur = () => end();
        window.addEventListener("mousemove", move);
        window.addEventListener("mouseup", end, true);
        window.addEventListener("blur", blur);
        return () => {
            window.removeEventListener("mousemove", move);
            window.removeEventListener("mouseup", end, true);
            window.removeEventListener("blur", blur);
            end();
        };
    }, [editor, panelVisible]);
    // Keep the popup outside the panel's blur layer and position it before it is painted.
    useLayoutEffect(() => {
        const panel = panelRef.current;
        if (!panelVisible || !previewOptionsOpen || !panel) return;
        const updatePosition = () => {
            const rect = panel.getBoundingClientRect();
            const menu = previewMenuRef.current;
            if (!menu) return;
            const gap = rect.width * 8 / 380;
            const left = rect.right + gap + menu.offsetWidth <= window.innerWidth
                ? rect.right + gap : rect.left - gap - menu.offsetWidth;
            const next = {
                left: Math.max(0, left),
                top: Math.max(0, Math.min(rect.top, window.innerHeight - menu.offsetHeight - gap))
            };
            setPreviewMenuPosition(current => current.left === next.left && current.top === next.top ? current : next);
        };
        updatePosition();
        return observePanelLayout(panel, updatePosition);
    }, [panelVisible, previewOptionsOpen, panelPosition?.left, panelPosition?.bottom]);
    const paletteRef = useRef<HTMLDivElement | null>(null);
    const paletteDragOffset = useRef<{ x: number; y: number } | null>(null);
    const paletteResizeStart = useRef<{ y: number; height: number; top: number } | null>(null);
    const [palettePosition, setPalettePosition] = useState<{ left: number; top: number } | null>(null);
    const [paletteHeight, setPaletteHeight] = useState(320);
    const [paletteAdjusting, setPaletteAdjusting] = useState(false);
    const paletteTitle = (title: string) => paletteAdjusting ? undefined : title;

    const beginPaletteAdjustment = () => {
        setProfileDropdownOpen(false);
        setPaletteAdjusting(true);
    };

    const togglePalette = () => {
        setProfileDropdownOpen(false);
        setPaletteAdjusting(false);
        if (!vegetationPaletteActive) {
            const rect = panelRef.current?.getBoundingClientRect();
            const saved = (paletteWindowLayout || "").split(",").map(Number);
            if (saved.length === 3 && saved.every(Number.isFinite) && saved[0] >= 0 && saved[1] >= 0 && saved[2] >= 230) {
                const height = Math.max(230, Math.min(window.innerHeight - 16, saved[2]));
                const width = paletteRef.current?.getBoundingClientRect().width ?? 460;
                setPaletteHeight(height);
                setPalettePosition({
                    left: Math.max(8, Math.min(window.innerWidth - width - 8, saved[0])),
                    top: Math.max(8, Math.min(window.innerHeight - height - 8, saved[1]))
                });
            } else if (palettePosition === null && rect) {
                setPalettePosition({
                    left: Math.max(8, Math.min(window.innerWidth - 360, rect.right + 18)),
                    top: Math.max(8, Math.min(window.innerHeight - paletteHeight - 8, rect.top - 20))
                });
            }
        }
        fire("ToggleVegetationPalette");
    };

    useEffect(() => {
        if (!vegetationPaletteActive) {
            setPaletteAdjusting(false);
            return;
        }
        const onMove = (event: MouseEvent) => {
            if (paletteResizeStart.current) {
                const start = paletteResizeStart.current;
                setPaletteHeight(Math.max(230, Math.min(
                    window.innerHeight - start.top - 8,
                    start.height + event.clientY - start.y
                )));
                return;
            }
            if (!paletteDragOffset.current) return;
            const width = paletteRef.current?.getBoundingClientRect().width ?? 350;
            const height = paletteRef.current?.getBoundingClientRect().height ?? 230;
            setPalettePosition({
                left: Math.max(8, Math.min(window.innerWidth - width - 8, event.clientX - paletteDragOffset.current.x)),
                top: Math.max(8, Math.min(window.innerHeight - height - 8, event.clientY - paletteDragOffset.current.y))
            });
        };
        const onUp = (event: MouseEvent) => {
            if (paletteDragOffset.current || paletteResizeStart.current) {
                setPaletteAdjusting(false);
                const rect = paletteRef.current?.getBoundingClientRect();
                if (rect) {
                    fire("SavePaletteWindowLayout", [rect.left, rect.top, rect.height].map(Math.round).join(","));
                    fire("SetPointerOverUI", event.clientX >= rect.left && event.clientX <= rect.right &&
                        event.clientY >= rect.top && event.clientY <= rect.bottom);
                }
            }
            paletteDragOffset.current = null;
            paletteResizeStart.current = null;
        };
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
        return () => {
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
            paletteDragOffset.current = null;
            paletteResizeStart.current = null;
        };
    }, [vegetationPaletteActive]);

    useEffect(() => {
        if (!nativeEditorLauncher) return;

        const onLauncherClick = (event: MouseEvent) => {
            if (event.button !== 0 || !(event.target instanceof Element)) return;

            const button = event.target.closest("button,[role='button']");
            if (!event.target.closest(editorLauncherSelector) &&
                !button?.querySelector(editorLauncherSelector)) return;

            event.stopImmediatePropagation();
            event.preventDefault();
            fire("ToggleEditorLauncher");
        };
        document.addEventListener("click", onLauncherClick, true);
        return () => document.removeEventListener("click", onLauncherClick, true);
    }, [nativeEditorLauncher]);

    useEffect(() => {
        if (!panelVisible || !vegetationPaletteActive) return;
        const onPlantClick = (event: MouseEvent) => {
            if (!(event.target instanceof Element) ||
                panelRef.current?.contains(event.target) ||
                paletteRef.current?.contains(event.target) ||
                previewMenuRef.current?.contains(event.target)) return;

            const catalogEntry = event.target.closest("[data-catalog-entry]");
            if (catalogEntry) {
                const control = catalogAssetControl(catalogEntry);
                const id = Number(catalogEntry.getAttribute("data-catalog-entry"));
                if (control?.contains(event.target) &&
                    !control.matches("[disabled],[aria-disabled='true'],[data-refused='true']") &&
                    Number.isSafeInteger(id) && id > 0) {
                    fire("QueueVegetationShortcut", id);
                }
                return;
            }

            if (editor) {
                // Capture the mouse binding before the editor reports the selected prefab.
                if (event.button === 0) {
                    fire("AddEditorVegetationFromMouse", 0, "");
                    return;
                }
                const picker = event.target.closest(
                    '[class*="item-picker"],[class*="itemPicker"],[data-uitag*="PrefabToolPanel"],[data-ui-tag*="PrefabToolPanel"]'
                );
                if (!picker) return;
                const labels = new Set<string>();
                let entry: Element | null = event.target;
                for (let depth = 0; entry && depth < 5; depth++, entry = entry.parentElement) {
                    const text = (entry.getAttribute("aria-label") ?? entry.textContent ?? "")
                        .trim().replace(/[⋯…]+$/, "").trim();
                    if (text && text.length <= 160) labels.add(text);
                }
                if (labels.size) fire("AddEditorVegetationFromMouse", event.button, Array.from(labels).join("\n"));
                return;
            }

            let candidate: HTMLElement | null = event.target instanceof HTMLElement
                ? event.target : event.target.parentElement;
            for (let depth = 0; candidate && depth < 5; depth++, candidate = candidate.parentElement) {
                const rect = candidate.getBoundingClientRect();
                if (rect.width >= 55 && rect.width <= 180 &&
                    rect.height >= 55 && rect.height <= 180 &&
                    rect.width / rect.height >= 0.65 && rect.width / rect.height <= 1.5 &&
                    rect.top > window.innerHeight * 0.6 &&
                    rect.bottom < window.innerHeight - 20 &&
                    (candidate.matches("button,[role='button']") ||
                     candidate.querySelector("img,svg") !== null)) {
                    fire("QueueVegetationShortcut", 0);
                    break;
                }
            }
        };
        document.addEventListener("mousedown", onPlantClick, true);
        return () => document.removeEventListener("mousedown", onPlantClick, true);
    }, [editor, panelVisible, vegetationPaletteActive]);

    useEffect(() => {
        if (nativeEditorLauncher || !visible) return;

        const mount = document.createElement("span");
        mount.className = styles.launcherMount;
        const find = () => {
            const labels = Array.from(document.querySelectorAll("div,span")) as HTMLElement[];
            const candidates = labels.filter(element => {
                const text = element.textContent?.trim() || "";
                if (text !== toolModeTitle &&
                    !["Werkzeugmodus", "Tool Mode"].includes(text)) {
                    return false;
                }

                const rect = element.getBoundingClientRect();
                if (rect.width <= 0 || rect.height <= 0) return false;

                const row = element.parentElement;
                return (row?.querySelectorAll("button").length ?? 0) >= 4;
            });

            const label = candidates.sort((a, b) =>
                b.getBoundingClientRect().top - a.getBoundingClientRect().top
            )[0];
            const row = label?.parentElement;
            if (!row) return;
            const rest = Array.from(row.children).filter(element => element !== label) as HTMLElement[];
            const controls = rest.find(element => element.querySelector("button")) || rest[0];
            if (controls) {
                if (mount.parentElement !== controls) {
                    controls.appendChild(mount);
                }
            } else if (mount.parentElement !== row) {
                row.appendChild(mount);
            }
            setTarget(mount);
        };

        find();
        let frame: number | undefined;
        const scheduleFind = () => {
            if (mount.isConnected || frame !== undefined) return;
            frame = window.requestAnimationFrame(() => {
                frame = undefined;
                if (!mount.isConnected) find();
            });
        };
        const observer = new MutationObserver(scheduleFind);
        observer.observe(document.body, { childList: true, subtree: true });

        const timer = window.setInterval(scheduleFind, 250);
        return () => {
            observer.disconnect();
            window.clearInterval(timer);
            if (frame !== undefined) window.cancelAnimationFrame(frame);
            fire("SetPointerOverUI", false);
            mount.remove();
        };
    }, [nativeEditorLauncher, toolModeTitle, visible]);

    const panelTheme = VanillaComponentResolver.instance.toolOptionsPanelTheme?.toolOptionsPanel;
    const findPreviousToolPanel = () => {
        let current = target?.parentElement || null;
        let candidate: HTMLElement | null = null;
        const nativeClasses = typeof panelTheme === "string" ? panelTheme.split(/\s+/).filter(Boolean) : [];

        while (current && current !== document.body) {
            if (current.contains(panelRef.current)) return candidate;
            if (nativeClasses.some(name => current!.classList.contains(name))) return current;

            const rect = current.getBoundingClientRect();
            const text = current.textContent || "";
            if (rect.width >= 260 && rect.width <= 700 &&
                rect.height >= 180 &&
                (text.includes(toolModeTitle) ||
                    text.includes("Werkzeugmodus") ||
                    text.includes("Tool Mode"))) {
                candidate = current;
            }
            current = current.parentElement;
        }
        return candidate;
    };

    const rememberTreeControllerPosition = () => {
        const candidate = findPreviousToolPanel();
        if (!candidate) return;
        const rect = candidate.getBoundingClientRect();
        setDockPosition({
            left: Math.max(0, rect.left),
            bottom: Math.max(0, window.innerHeight - rect.bottom)
        });
    };

    useLayoutEffect(() => {
        if (editor || !visible || !panelVisible || !target) return;

        const hiddenAttribute = "data-afb-previous-tool-panel";
        let hiddenPanel: HTMLElement | null = null;
        const hidePreviousPanel = () => {
            if (hiddenPanel?.contains(target) && hiddenPanel.isConnected) return;

            hiddenPanel?.removeAttribute(hiddenAttribute);
            hiddenPanel = target.isConnected ? findPreviousToolPanel() : null;
            hiddenPanel?.setAttribute(hiddenAttribute, "");
        };

        // The game can rebuild the tool options when AFB restores the last mode.
        // Follow the launcher as it is attached to the replacement panel.
        hidePreviousPanel();
        const observer = new MutationObserver(hidePreviousPanel);
        observer.observe(document.body, { childList: true, subtree: true });
        return () => {
            observer.disconnect();
            hiddenPanel?.removeAttribute(hiddenAttribute);
        };
    }, [editor, panelVisible, visible, target, toolModeTitle, panelTheme]);

    useEffect(() => {
        if (!panelVisible || (!visible && !editor)) return;

        const hiddenRows = new Map<HTMLElement, string>();
        const normalizeLabel = (value: string) =>
            value.trim().replace(/\s+/g, " ").toLocaleLowerCase();
        const externalBrushLabels = new Set([
            "Pinselgröße",
            "Pinselstärke",
            "Brush Size",
            "Brush Strength",
            "Tamaño de pincel",
            "Tamaño del pincel",
            "Fuerza de pincel",
            "Fuerza del pincel",
            "Taille du pinceau",
            "Force du pinceau",
            "Dimensione pennello",
            "Robustezza pennello",
            "Forza pennello",
            brushSizeTitle,
            brushStrengthTitle
        ].map(normalizeLabel).filter(Boolean));

        const brushLabels = Array.from(externalBrushLabels);
        const belongsToBrush = (node: Node) =>
            panelRef.current?.contains(node) || paletteRef.current?.contains(node) ||
            previewMenuRef.current?.contains(node);
        const hideExternalBrushRow = (element: HTMLElement) => {
            if (belongsToBrush(element) ||
                !externalBrushLabels.has(normalizeLabel(element.textContent || ""))) return;

            const row = element.parentElement;
            if (!row || hiddenRows.has(row)) return;

            hiddenRows.set(row, row.style.display);
            row.style.setProperty("display", "none", "important");
        };

        document.querySelectorAll<HTMLElement>("div,span").forEach(hideExternalBrushRow);
        const observer = new MutationObserver(records => {
            for (const record of records) {
                if (belongsToBrush(record.target)) continue;
                for (const node of Array.from(record.addedNodes)) {
                    if (belongsToBrush(node)) continue;

                    if (node instanceof HTMLElement) {
                        const text = normalizeLabel(node.textContent || "");
                        if (!brushLabels.some(label => text.includes(label))) continue;
                        if (node.matches("div,span")) hideExternalBrushRow(node);
                        node.querySelectorAll<HTMLElement>("div,span").forEach(hideExternalBrushRow);
                    } else if (node.nodeType === Node.TEXT_NODE &&
                        record.target instanceof HTMLElement && record.target.matches("div,span")) {
                        hideExternalBrushRow(record.target);
                    }
                }
            }
        });
        observer.observe(document.body, { childList: true, subtree: true });

        return () => {
            observer.disconnect();
            for (const [row, display] of hiddenRows) {
                row.style.display = display;
            }
        };
    }, [panelVisible, visible, editor, brushSizeTitle, brushStrengthTitle]);

    if (!visible && !(editor && panelVisible)) return null;

    const resolver = VanillaComponentResolver.instance;
    const Tooltip = resolver.Tooltip;
    const tooltipTheme = resolver.descriptionTooltipTheme;
    const previewOptionsButton = (
        <button type="button"
            className={classNames(styles.previewOptionsButton, previewOptionsOpen && styles.selected)}
            aria-label={t.previewOptions} aria-expanded={previewOptionsOpen}
            aria-controls="advanced-forest-brush-preview-options"
            title={Tooltip ? undefined : t.previewOptions}
            onClick={() => setPreviewOptionsOpen(open => !open)}>
            <svg viewBox="0 0 32 32" aria-hidden="true">
                <path d="M6 8h20M6 16h20M6 24h20" />
                <circle cx="12" cy="8" r="3" /><circle cx="21" cy="16" r="3" /><circle cx="12" cy="24" r="3" />
            </svg>
        </button>
    );
    const previewChoices: Array<[number, string, string]> = pathForest
        ? [[0, t.previewLegacy, t.previewLegacyTip], [1, t.previewNormal, t.previewNormalTip], [2, t.previewDetailBeta, t.previewDetailTip]]
        : [[0, t.previewLegacy, t.previewLegacyTip], [1, t.previewDetail, t.previewDetailTip]];
    const launcherButton = (
        <button
            className={classNames(styles.toolModeButton, panelVisible && styles.launcherSelected)}
            title={Tooltip ? undefined : (panelVisible ? t.close : t.open)}
            aria-label={panelVisible ? t.close : t.open}
            onClick={() => {
                if (!panelVisible) rememberTreeControllerPosition();
                fire("TogglePanel");
            }}
        >
            <img src={forestIcon} alt="" />
        </button>
    );
    const launcher = Tooltip
        ? (
            <Tooltip tooltip={<div className={tooltipTheme?.title}>{panelVisible ? t.close : t.open}</div>}>
                {launcherButton}
            </Tooltip>
        )
        : launcherButton;

    const backButton = (
        <button
            className={styles.backButton}
            onClick={() => fire("TogglePanel")}
            title={Tooltip ? undefined : t.back}
            aria-label={t.back}
        >
            <svg viewBox="0 0 32 32" aria-hidden="true">
                <path d="M19 7 10 16l9 9" />
                <path d="M11 16h14" />
            </svg>
        </button>
    );
    const backControl = Tooltip
        ? (
            <Tooltip tooltip={<div className={tooltipTheme?.title}>{t.back}</div>}>
                {backButton}
            </Tooltip>
        )
        : backButton;

    const anarchyIcon = anarchyEnabled ? ANARCHY_COLORED_ICON : ANARCHY_STANDARD_ICON;
    const anarchyButton = (
        <button
            type="button"
            className={classNames(styles.anarchyButton, anarchyEnabled && styles.anarchyButtonActive)}
            aria-label={t.anarchy}
            aria-pressed={anarchyEnabled}
            title={Tooltip ? undefined : t.anarchyTip}
            onClick={event => {
                event.preventDefault();
                event.stopPropagation();
                trigger("Anarchy", "AnarchyToggled");
            }}
        >
            <span className={styles.anarchyIcon} aria-hidden="true">
                {loadedAnarchyIcon !== anarchyIcon && (
                    <svg viewBox="0 0 32 32">
                        <circle cx="16" cy="16" r="13" fill="none" stroke="currentColor" strokeWidth="2" />
                        <path d="M8 25 16 5l8 20M11 19h10" fill="none" stroke="currentColor" strokeWidth="3" strokeLinejoin="round" />
                    </svg>
                )}
                {failedAnarchyIcon !== anarchyIcon && (
                    <img key={anarchyIcon} src={anarchyIcon} alt=""
                        onLoad={() => setLoadedAnarchyIcon(anarchyIcon)}
                        onError={() => setFailedAnarchyIcon(anarchyIcon)} />
                )}
            </span>
        </button>
    );
    const anarchyControl = Tooltip
        ? <Tooltip tooltip={<><div className={tooltipTheme?.title}>{t.anarchy}</div><div className={tooltipTheme?.content}>{t.anarchyTip}</div></>}>{anarchyButton}</Tooltip>
        : anarchyButton;

    const tooltipButton = (
        glyph: GlyphName,
        selected: boolean,
        title: string,
        description: string,
        onClick: () => void
    ) => {
        const button = (
            <button
                aria-label={title}
                className={classNames(styles.iconButton, selected && styles.selected)}
                onClick={onClick}
            >
                <Glyph name={glyph} />
            </button>
        );
        return Tooltip
            ? <Tooltip key={glyph} tooltip={<><div className={tooltipTheme?.title}>{title}</div><div className={tooltipTheme?.content}>{description}</div></>}>{button}</Tooltip>
            : <span key={glyph}>{button}</span>;
    };

    const vegetationAction = (label: string, description: string, selected: boolean, onClick: () => void) => {
        const button = (
            <button type="button" className={classNames(styles.paletteToggle, selected && styles.selected)}
                aria-pressed={selected} title={Tooltip ? undefined : description} onClick={onClick}>
                {label}
            </button>
        );
        return <div className={styles.vegetationAction}>
            {Tooltip
                ? <Tooltip tooltip={<>
                    <div className={tooltipTheme?.title}>{label}</div>
                    <div className={tooltipTheme?.content}>{description}</div>
                </>}>{button}</Tooltip>
                : button}
        </div>;
    };

    const noiseGlyphs: GlyphName[] = ["uniform", "natural", "clusters", "clearings", "edge"];
    const ageModes: Array<[GlyphName, number, string, string]> = [
        ["sapling", TREE_AGE.Sapling, t.sapling, t.saplingTip],
        ["youngTree", TREE_AGE.Young, t.youngTree, t.youngTreeTip],
        ["matureTree", TREE_AGE.Mature, t.matureTree, t.matureTreeTip],
        ["elderlyTree", TREE_AGE.Elderly, t.elderlyTree, t.elderlyTreeTip],
        ["deadTree", TREE_AGE.Dead, t.deadTree, t.deadTreeTip]
    ];

    return (
        <Portal>
            {target && !nativeEditorLauncher ? createPortal(launcher, target) : null}
            {panelVisible && (
                <div
                    ref={panelRef}
                    className={classNames(panelTheme, styles.panel, editor && styles.editorPanel)}
                    style={panelPosition ? { left: panelPosition.left, bottom: panelPosition.bottom } : undefined}
                    onMouseEnter={() => fire("SetPointerOverUI", true)}
                    onMouseLeave={() => { if (!editorDrag.current) fire("SetPointerOverUI", false); }}
                >
                    <div className={styles.header}>
                        {editor && <div className={styles.editorDragGrip} title={t.moveEditorPanel}
                            onMouseDown={event => {
                                const rect = panelRef.current?.getBoundingClientRect();
                                if (event.button !== 0 || !rect) return;
                                event.preventDefault();
                                event.stopPropagation();
                                editorDrag.current = {
                                    x: event.clientX - rect.left, y: event.clientY - rect.bottom
                                };
                                fire("SetPointerOverUI", true);
                            }}><span /></div>}
                        <div className={styles.previewOptionsAnchor} ref={previewOptionsRef}>
                            {Tooltip
                                ? <Tooltip tooltip={<div className={tooltipTheme?.title}>{t.previewOptions}</div>}>{previewOptionsButton}</Tooltip>
                                : previewOptionsButton}

                        </div>
                        {backControl}
                        {anarchyControl}
                    </div>

                    <div className={styles.content}>
                        {(!singleTree || avenueAvailable) && <>
                            <div className={styles.vegetationActions}>
                                {!singleTree && !avenue && <button type="button"
                                    className={classNames(styles.paletteToggle, pathForest && styles.selected)}
                                    aria-pressed={pathForest}
                                    onClick={() => fire("TogglePathForest")}>{t.pathForest}</button>}
                                {avenueAvailable && <button type="button"
                                    className={classNames(styles.paletteToggle, avenue && styles.selected)}
                                    aria-pressed={avenue}
                                    onClick={() => fire("ToggleAvenue")}>{t.avenue}</button>}
                            </div>
                            <div className={styles.divider} />
                        </>}
                        {avenue && <>
                            <div className={styles.groupingRow} role="group" aria-label={t.avenue}>
                                {[t.avenueBoth, t.avenueLeft, t.avenueRight].map((label, side) =>
                                    <span key={side} className={styles.groupingSlot}>
                                        <button type="button" aria-pressed={avenueSide === side}
                                            className={classNames(styles.groupingButton, label.length > 6 && styles.longLabel, avenueSide === side && styles.selected)}
                                            onClick={() => fire("SetAvenueSide", side)}>{label}</button>
                                    </span>
                                )}
                            </div>
                            <div className={styles.avenueDistances}>
                                <NumberControl label={t.avenueSpacing} value={avenueSpacing} min={4} max={60} step={0.5} unit="m"
                                    downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetAvenueSpacing", value)} />
                                <NumberControl label={t.avenueOffset} value={avenueOffset} min={0} max={30} step={0.5} unit="m"
                                    downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.avenueOffsetTip} labelOnlyTooltip
                                    onChange={value => fire("SetAvenueOffset", value)} />
                                <NumberControl label={t.avenueJunctionDistance} value={avenueJunctionDistance} min={0} max={30} step={0.5} unit="m"
                                    downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.avenueJunctionDistanceTip} labelOnlyTooltip
                                    onChange={value => fire("SetAvenueJunctionDistance", value)} />
                            </div>
                            {!vegetationPaletteActive && avenueTreeNames.length > 1 &&
                                <div className={styles.hint} title={avenueTreeNames.join(", ")}>
                                    {`${t.closeVegetation} · ${avenueTreeNames.length}`}
                                </div>}
                            <div className={styles.hint} role="status">
                                {avenueBlocked ? t.avenueBlocked : !avenueRoadSelected ? t.avenueSelect
                                    : avenuePointCount === 0 ? t.avenueEmpty : `${avenuePointCount} · ${t.avenueReady}`}
                            </div>
                            <div className={styles.vegetationActions}>
                                <button type="button" className={styles.paletteToggle}
                                    disabled={!avenueRoadSelected || avenuePointCount === 0}
                                    onClick={() => fire("ConfirmAvenue")}>{t.avenuePlant}</button>
                                <button type="button" className={styles.paletteToggle}
                                    disabled={!avenueCanUndo}
                                    onClick={() => fire("UndoAvenue")}>{t.avenueUndo}</button>
                            </div>
                        </>}
                        {!avenue && <div className={styles.distributionRow}>
                            <div className={styles.settingLabel}>{t.shape}</div>
                            <div className={styles.iconRow}>
                                {singleTreeAvailable && tooltipButton("singleTree", singleTree, t.singleTree, t.singleTreeTip, () => fire("SelectSingleTree"))}
                                {tooltipButton("circle", !singleTree && shape === 0, t.circle, t.circleTip, () => fire("SetShape", 0))}
                                {tooltipButton("square", !singleTree && shape === 1, t.square, t.squareTip, () => fire("SetShape", 1))}
                                {tooltipButton("rectangle", !singleTree && shape === 2, t.rectangle, t.rectangleTip, () => fire("SetShape", 2))}
                                {tooltipButton("polygon", !singleTree && shape === 3, t.polygon, t.polygonTip, () => fire("SetShape", 3))}
                            </div>
                        </div>}

                        {!singleTree && !avenue && <>
                            {shape === 0 && (
                                <NumberControl
                                    label={t.brushSize}
                                    value={circleBrushSize}
                                    min={10}
                                    max={1000}
                                    step={10}
                                    unit="m"
                                    downTooltip={t.minus}
                                    upTooltip={t.plus}
                                    onChange={value => fire("SetCircleBrushSize", value)}
                                />
                            )}

                            {shape === 1 && (
                                <NumberControl label={t.size} value={shapeWidth} min={10} max={1000} step={10} unit="m" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetShapeWidth", value)} />
                            )}

                            {shape === 2 && (
                                <>
                                    <NumberControl label={t.width} value={shapeWidth} min={10} max={1000} step={10} unit="m" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetShapeWidth", value)} />
                                    <NumberControl label={t.length} value={shapeLength} min={10} max={1000} step={10} unit="m" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetShapeLength", value)} />
                                </>
                            )}

                            {(shape === 1 || shape === 2 ||
                                (shape === 3 && polygonClosed)) && (
                                    <NumberControl label={t.rotation} value={Math.round(rotation)} min={0} max={359} step={5} unit="°" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetRotation", value)} />
                                )}

                            {shape === 3 && (
                                <div className={styles.polygonStatus}>
                                    <span className={polygonClosed ? styles.ready : undefined}>
                                        {polygonClosed ? t.polygonReady : t.polygonDrawing} · {polygonPointCount} {t.polygonPoints}
                                    </span>
                                    <button onClick={() => fire("ResetPolygon")}>{t.polygonReset}</button>
                                </div>
                            )}

                            <NumberControl label={t.density} value={density} min={10} max={300} step={density < 100 ? 5 : 10} unit="%" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetDensity", value)} />
                        </>}

                        <div className={styles.divider} />
                        <div className={styles.distributionRow}>
                            <div className={styles.settingLabel}>{t.treeAge}</div>
                            <div className={styles.iconRow}>
                                {decorationModeAvailable && tooltipButton("preserveAge", preserveAge, t.preserveAge, t.preserveAgeTip, () => {
                                    trigger(mod.id, "SetDecorationMode", !preserveAge);
                                    trigger("Tree_Controller", "PreserveAgeToggled", !preserveAge);
                                })}
                                {tooltipButton(
                                    "ageNatural",
                                    selectedAges === NATURAL_AGE_MASK,
                                    t.naturalAge,
                                    t.naturalAgeTip,
                                    () => fire("SetTreeAgeMask", NATURAL_AGE_MASK)
                                )}
                                {ageModes.map(([glyph, age, title, description]) =>
                                    tooltipButton(glyph, (selectedAges & age) === age, title, description, () => fire("ToggleTreeAge", age))
                                )}
                            </div>
                        </div>

                        <div className={styles.divider} />
                        <div className={classNames(styles.vegetationActions, styles.vegetationShortcutRow)}>
                            {!singleTree && vegetationAction(
                                vegetationPaletteActive ? t.closeVegetation : t.openVegetation,
                                t.vegetationHint, vegetationPaletteActive, togglePalette)}
                            {!singleTree && !avenue && vegetationAction(t.fillGaps, t.fillGapsTip,
                                fillVegetationGaps, () => fire("ToggleFillVegetationGaps"))}
                            {vegetationAction(t.randomRotation, t.randomRotationTip,
                                randomVegetationRotation, () => fire("ToggleRandomVegetationRotation"))}
                        </div>

                        {!singleTree && !avenue && fillVegetationGaps &&
                            <VegetationSpacingControl label={t.spacing} tooltipText={t.spacingTip}
                                downTooltip={t.minus} upTooltip={t.plus} />}

                        {!singleTree && !avenue && <>
                            {pathForest && <div className={styles.noiseSettings}>
                                <div className={styles.hint}>{t.pathForestHint}</div>
                                <div className={styles.hint} role="status">{pathCount > 0
                                    ? `${t.pathDetected}: ${pathCount}` : t.pathNone}</div>
                                <div className={styles.pathControlsGrid}>
                                    <div className={styles.pathControlsPair}>
                                        <div className={styles.pathControlCell}><NumberControl label={t.pathGap} value={pathGap} min={0} max={50} step={1} unit="m" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathGapTip} onChange={value => fire("SetPathGap", value)} /></div>
                                        <div className={styles.pathControlCell}><NumberControl label={t.pathWidth} value={pathWidth} min={10} max={300} step={10} unit="m" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathWidthTip} onChange={value => fire("SetPathWidth", value)} /></div>
                                    </div>
                                    <div className={styles.pathControlsPair}>
                                        <div className={styles.pathControlCell}><NumberControl label={t.pathTransition} value={pathTransition} min={1} max={100} step={1} unit="m" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathTransitionTip} onChange={value => fire("SetPathTransition", value)} /></div>
                                        <div className={styles.pathControlCell}><NumberControl label={t.pathClearings} value={pathClearings} min={0} max={80} step={5} unit="%" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathClearingsTip} onChange={value => fire("SetPathClearings", value)} /></div>
                                    </div>
                                    <div className={styles.pathControlsPair}>
                                        <div className={styles.pathControlCell}><NumberControl label={t.pathClearingSize} value={pathClearingSize} min={10} max={200} step={5} unit="m" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathClearingSizeTip} onChange={value => fire("SetPathClearingSize", value)} /></div>
                                        <div className={classNames(styles.pathControlCell, styles.seedControlCell)}><NumberControl label={t.pathSeed} value={pathSeed} min={1} max={999999} step={1} unit="" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.pathSeedTip} onChange={value => fire("SetPathSeed", value)} /></div>
                                    </div>
                                </div>
                                <button type="button" className={styles.paletteToggle}
                                    onClick={() => fire("RerollPathForest")}>{t.pathReroll}</button>
                            </div>}
                            {!pathForest && <div className={styles.distributionRow}>
                                <div className={styles.settingLabel}>{t.distribution}</div>
                                <div className={styles.iconRow}>
                                    {noiseGlyphs.map((glyph, index) =>
                                        tooltipButton(glyph, noiseMode === index, t.modes[index][0], t.modes[index][1], () => fire("SetNoiseMode", index))
                                    )}
                                </div>
                            </div>}

                            {(pathForest || noiseMode !== 0 || vegetationGrouping !== 0) && (
                                <div className={styles.noiseSettings}>
                                    <NumberControl label={t.noiseSize} value={noiseScale} min={10} max={200} step={5} unit="m" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.noiseSizeTip} onChange={value => fire("SetNoiseScale", value)} />
                                    {(pathForest || noiseMode !== 0) && <NumberControl label={t.irregularity} value={noiseStrength} min={0} max={100} step={5} unit="%" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.irregularityTip} onChange={value => fire("SetNoiseStrength", value)} />}
                                </div>
                            )}

                            <div className={classNames(styles.distributionRow, styles.vegetationGroupingRow)}>
                                <div className={classNames(styles.settingLabel, t.vegetationGrouping.length > 15 && styles.longLabel)}>{t.vegetationGrouping}</div>
                                <div className={styles.groupingRow}>
                                    {t.groupingLevels.map((label, index) => {
                                        const button = (
                                            <button
                                                type="button"
                                                aria-label={label}
                                                aria-pressed={vegetationGrouping === index}
                                                className={classNames(styles.groupingButton, label.length > 6 && styles.longLabel, vegetationGrouping === index && styles.selected)}
                                                onClick={() => fire("SetVegetationGrouping", index)}
                                            >{label}</button>
                                        );
                                        return (
                                            <span key={index} className={styles.groupingSlot}>
                                                {Tooltip
                                                    ? <Tooltip tooltip={<><div className={tooltipTheme?.title}>{label}</div><div className={tooltipTheme?.content}>{t.vegetationGroupingTip}</div></>}>{button}</Tooltip>
                                                    : button}
                                            </span>
                                        );
                                    })}
                                </div>
                            </div>
                        </>}
                    </div>
                </div>
            )}

            {panelVisible && previewOptionsOpen && (
                <div ref={previewMenuRef} id="advanced-forest-brush-preview-options"
                    style={{ left: `${previewMenuPosition.left}px`, top: `${previewMenuPosition.top}px` }}
                    onMouseEnter={() => fire("SetPointerOverUI", true)}
                    onMouseLeave={() => fire("SetPointerOverUI", false)}
                    className={classNames(panelTheme, styles.previewOptionsMenu)}>
                    {!singleTree && !avenue && <>
                        <strong>{`${t.preview} – ${pathForest ? t.roadPreview : t.forestPreview}`}</strong>
                        <div className={styles.previewChoices} role="group" aria-label={t.preview}>
                            {previewChoices.map(([value, label, tip]) => {
                                const selected = (pathForest ? roadPreview : forestPreview) === value;
                                const button = <button type="button"
                                    className={classNames(styles.previewChoice, selected && styles.selected)}
                                    aria-pressed={selected} title={Tooltip ? undefined : tip}
                                    onClick={() => fire(pathForest ? "SetRoadPreview" : "SetForestPreview", value)}>{label}</button>;
                                return <div key={value} className={styles.previewChoiceSlot}>
                                    {Tooltip ? <Tooltip tooltip={<><div className={tooltipTheme?.title}>{label}</div><div className={tooltipTheme?.content}>{tip}</div></>}>{button}</Tooltip> : button}
                                </div>;
                            })}
                        </div>
                        <div className={styles.divider} />
                    </>}
                    <strong>{t.randomRotation}</strong>
                    <NumberControl label={t.randomRotationMin} value={randomRotationMin} min={0} max={randomRotationMax} step={5} unit="°" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetRandomRotationMin", value)} />
                    <NumberControl label={t.randomRotationMax} value={randomRotationMax} min={randomRotationMin} max={360} step={5} unit="°" downTooltip={t.minus} upTooltip={t.plus} onChange={value => fire("SetRandomRotationMax", value)} />
                    <NumberControl label={t.randomRotationChance} value={randomRotationChance} min={0} max={100} step={5} unit="%" downTooltip={t.minus} upTooltip={t.plus} tooltipText={t.randomRotationChanceTip} onChange={value => fire("SetRandomRotationChance", value)} />
                </div>
            )}
            {panelVisible && !singleTree && vegetationPaletteActive && (
                <div
                    ref={paletteRef}
                    className={classNames(panelTheme, styles.paletteWindow)}
                    style={{ left: `${palettePosition?.left ?? 560}px`, top: `${palettePosition?.top ?? 400}px`, height: `${paletteHeight}px` }}
                    onMouseEnter={() => fire("SetPointerOverUI", true)}
                    onMouseLeave={() => {
                        if (!paletteDragOffset.current && !paletteResizeStart.current)
                            fire("SetPointerOverUI", false);
                    }}
                    onMouseDown={event => event.stopPropagation()}
                    onClick={event => event.stopPropagation()}
                    onContextMenu={event => { event.preventDefault(); event.stopPropagation(); }}
                >
                    <div className={styles.paletteWindowHeader} onMouseDown={event => {
                        if (event.button !== 0 || (event.target as HTMLElement).closest("button")) return;
                        const rect = paletteRef.current?.getBoundingClientRect();
                        if (!rect) return;
                        event.preventDefault();
                        paletteDragOffset.current = { x: event.clientX - rect.left, y: event.clientY - rect.top };
                        beginPaletteAdjustment();
                    }}>
                        <strong>{t.vegetation}</strong>
                        <button type="button" aria-label={t.closeVegetation} title={paletteTitle(t.closeVegetation)} onClick={togglePalette}>×</button>
                    </div>
                    <div className={styles.paletteControls}>
                        <div className={styles.paletteHeading}>
                            <button type="button" title={paletteTitle(t.vegetationHint)} disabled={addableVegetationIndex <= 0}
                                onClick={() => fire("AddCurrentVegetation", addableVegetationIndex)}>{t.addVegetation}</button>
                            <button type="button" disabled={!vegetationPalette.length} onClick={() => fire("ClearVegetation")}>{t.clearVegetation}</button>
                            <button type="button" aria-expanded={profileRow === "saved"}
                                className={classNames(profileRow === "saved" && styles.profilesSelected)}
                                onClick={() => toggleProfileRow("saved")}>{t.profiles}</button>
                            <button type="button" aria-expanded={profileRow === "new"}
                                className={classNames(profileRow === "new" && styles.profilesSelected)}
                                onClick={() => toggleProfileRow("new")}>{t.newProfile}</button>
                        </div>
                        {profileRow === "new" && <div className={styles.profileRow}>
                            <div className={styles.paletteHeading}>
                                <input type="text" className={styles.profileName} maxLength={48}
                                    value={profileDraft} placeholder={t.profileName} aria-label={t.profileName}
                                    onChange={event => setProfileDraft(event.currentTarget.value)}
                                    onKeyDown={event => event.stopPropagation()} />
                                <button type="button" disabled={!profileName || profileNameTaken || !vegetationPalette.length}
                                    onClick={() => {
                                        pendingProfile.current = profileName;
                                        fire("CreateVegetationProfile", profileName);
                                    }}>{t.saveProfile}</button>
                            </div>
                            {profileNameTaken && <div className={styles.hint} role="status">{t.profileNameTaken}</div>}
                        </div>}
                        {profileRow === "saved" && <div className={styles.profileRow}>
                            <div className={classNames(styles.paletteHeading, styles.profileSelection)}>
                                <div className={styles.profileCombo}>
                                    <button ref={profileToggleRef} type="button" className={styles.profileComboToggle}
                                        disabled={!profileNames.length} aria-label={t.selectProfile}
                                        aria-expanded={profileDropdownOpen} title={paletteTitle(activeVegetationProfile || t.selectProfile)}
                                        onClick={() => setProfileDropdownOpen(!profileDropdownOpen)}>
                                        <span className={styles.profileComboLabel}>{activeVegetationProfile || t.selectProfile}</span>
                                        <Chevron up={profileDropdownOpen} />
                                    </button>
                                    {profileDropdownOpen && <div ref={profileDropdownRef} className={styles.profileDropdown}>
                                        {profileNames.map(name => <button key={name} type="button"
                                            className={classNames(name === activeVegetationProfile && styles.profilesSelected)}
                                            aria-pressed={name === activeVegetationProfile} title={paletteTitle(name)}
                                            onClick={() => {
                                                fire("LoadVegetationProfile", name);
                                                setProfileDropdownOpen(false);
                                                profileToggleRef.current?.focus();
                                            }}>{name}</button>)}
                                    </div>}
                                </div>
                                <VegetationProfileUpdateButton activeProfile={activeVegetationProfile} label={t.updateProfile} />
                                <button type="button" disabled={!activeVegetationProfile} aria-label={t.deleteProfile}
                                    title={paletteTitle(t.deleteProfile)} onClick={() => fire("DeleteVegetationProfile", activeVegetationProfile)}>
                                    ×
                                </button>
                            </div>
                            {missingProfileVegetation !== 0 && <div className={styles.hint} role="status">
                                {missingProfileVegetation < 0 ? t.noProfilePlants : t.missingProfilePlants}
                            </div>}
                        </div>}
                        {profileRow && vegetationProfileStorageError &&
                            <div className={styles.hint} role="status">{t.profileStorageError}</div>}
                    </div>
                    <div className={styles.paletteList}>
                        {vegetationPalette.map((name, index) => <div className={styles.paletteItem} key={`${name}-${index}`}>
                            <VegetationIcon src={vegetationIcons[index] ?? ""} />
                            <span className={styles.vegetationName} title={paletteTitle(name)}>{name}</span>
                            <VegetationWeightInput key={name} name={name} label={t.vegetationWeight} tooltip={paletteTitle(t.vegetationWeightTip)}
                                value={vegetationWeights[index] ?? 100} onChange={value => fire("SetVegetationWeight", index, value)} />
                            <button type="button" title={paletteTitle(t.removeVegetation)} aria-label={`${t.removeVegetation}: ${name}`} onClick={() => fire("RemoveVegetation", index)}>×</button>
                        </div>)}
                    </div>
                    <div
                        className={styles.paletteResizeGrip}
                        aria-label={t.resizeVegetation}
                        onMouseDown={event => {
                            event.preventDefault();
                            event.stopPropagation();
                            const rect = paletteRef.current?.getBoundingClientRect();
                            if (!rect || event.button !== 0) return;
                            paletteResizeStart.current = { y: event.clientY, height: rect.height, top: rect.top };
                            beginPaletteAdjustment();
                        }}
                    />
                </div>
            )}
        </Portal>
    );
};

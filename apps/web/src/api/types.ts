// Transport types mirroring the API records in MoveStack.Application. All measurements are
// canonical integers (millimetres / grams); the client converts for display only.

export type UnitSystem = 'metric' | 'imperial';
export type UnloadPriority = 'needFirst' | 'normal' | 'needLast';
export type JobStatus = 'queued' | 'running' | 'succeeded' | 'failed' | 'cancelled';
export type LengthUnit = 'mm' | 'cm' | 'm' | 'in' | 'ft_in';
export type MassUnit = 'g' | 'kg' | 'lb';

export interface Measurement {
  value: number;
  unit: LengthUnit | MassUnit;
}

export interface Session {
  kind: 'anonymous' | 'guest' | 'user';
  user?: { id: string; email: string; createdAt: string } | null;
  guest?: { expiresAt: string } | null;
  csrfToken: string;
}

export interface CargoSpaceDetail {
  id: string;
  name: string;
  presetId?: string | null;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  maxPayloadG?: number | null;
  doorWidthMm: number;
  doorHeightMm: number;
}

export interface ItemTypeDetail {
  id: string;
  label: string;
  color: string;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  weightG: number;
  quantity: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoadG?: number | null;
  unloadPriority: UnloadPriority;
  notes?: string | null;
  sortOrder: number;
  createdAt: string;
}

export interface LatestJobSummary {
  id: string;
  status: JobStatus;
  stage: string;
  progressPercent: number;
  errorCode?: string | null;
  createdAt: string;
}

export interface ProjectDetail {
  id: string;
  name: string;
  note?: string | null;
  preferredUnits: UnitSystem;
  version: number;
  selectedPlanId?: string | null;
  createdAt: string;
  updatedAt: string;
  lastOpenedAt: string;
  guestExpiresAt?: string | null;
  cargoSpace: CargoSpaceDetail;
  itemTypes: ItemTypeDetail[];
  latestJob?: LatestJobSummary | null;
}

export interface ProjectSummary {
  id: string;
  name: string;
  preferredUnits: UnitSystem;
  itemTypeCount: number;
  totalInstances: number;
  cargoSpaceName: string;
  hasSelectedPlan: boolean;
  updatedAt: string;
  lastOpenedAt: string;
  guestExpiresAt?: string | null;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface CargoSpaceInput {
  name: string;
  presetId?: string | null;
  width: Measurement;
  height: Measurement;
  depth: Measurement;
  maxPayload?: Measurement | null;
  doorWidth?: Measurement | null;
  doorHeight?: Measurement | null;
}

export interface CreateProjectRequest {
  name: string;
  note?: string | null;
  preferredUnits: UnitSystem;
  cargoSpace: CargoSpaceInput;
}

export interface ItemInput {
  label: string;
  color: string;
  width: Measurement;
  height: Measurement;
  depth: Measurement;
  weight: Measurement;
  quantity: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoad?: Measurement | null;
  unloadPriority: UnloadPriority;
  notes?: string | null;
}

export interface ExpansionPreview {
  totalInstances: number;
  totalWeightG: number;
  totalVolumeMm3: number;
  spaceVolumeMm3: number;
  volumeRatio: number;
  payloadRatio?: number | null;
  oversized: { itemTypeId: string; label: string; reason: 'interior' | 'door' }[];
  instances: { instanceId: string; itemTypeId: string; label: string; index: number }[];
}

export interface CargoSpacePreset {
  id: string;
  name: string;
  category: 'van' | 'storage' | 'room';
  description: string;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  doorWidthMm: number;
  doorHeightMm: number;
  maxPayloadG?: number | null;
}

export interface ItemPreset {
  id: string;
  label: string;
  category: 'boxes' | 'furniture' | 'appliances' | 'other';
  widthMm: number;
  heightMm: number;
  depthMm: number;
  weightG: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoadG?: number | null;
  unloadPriority: UnloadPriority;
  color: string;
  note?: string | null;
}

export interface PresetCatalog {
  disclaimer: string;
  cargoSpaces: CargoSpacePreset[];
  items: ItemPreset[];
}

export interface ScoreBreakdown {
  placedRatio: number;
  volumeUtilization: number;
  payloadUtilization: number;
  balance: number;
  stability: number;
  accessibility: number;
  compactness: number;
  total: number;
}

export interface PlanWarning {
  code: string;
  message: string;
  instanceId?: string | null;
}

export interface UnplacedItem {
  instanceId: string;
  label: string;
  reason:
    | 'exceedsInterior'
    | 'exceedsDoor'
    | 'payloadExceeded'
    | 'noFreeRegion'
    | 'noValidSupport'
    | 'supportedLoadExceeded';
  message: string;
}

export interface PlanSummary {
  id: string;
  jobId: string;
  candidateIndex: number;
  label: string;
  strategyName: string;
  summary: string;
  placedCount: number;
  unplacedCount: number;
  totalInstances: number;
  usedVolumeMm3: number;
  placedWeightG: number;
  score: ScoreBreakdown;
  warnings: PlanWarning[];
  unplaced: UnplacedItem[];
  isManuallyEdited: boolean;
  version: number;
  createdAt: string;
  updatedAt: string;
}

export interface OptimizationJob {
  id: string;
  projectId: string;
  status: JobStatus;
  stage: string;
  progressPercent: number;
  seed: number;
  algorithmVersion: string;
  fingerprint: string;
  errorCode?: string | null;
  errorDetail?: string | null;
  cancellationRequested: boolean;
  createdAt: string;
  startedAt?: string | null;
  completedAt?: string | null;
  candidates: PlanSummary[];
}

export interface Placement {
  instanceId: string;
  x: number;
  y: number;
  z: number;
  rotation: number;
}

export interface PlacedInstance extends Placement {
  itemTypeId: string;
  label: string;
  color: string;
  index: number;
  widthMm: number;
  heightMm: number;
  depthMm: number;
  weightG: number;
  mustStayUpright: boolean;
  fragile: boolean;
  canHaveItemsOnTop: boolean;
  maxSupportedLoadG?: number | null;
  unloadPriority: UnloadPriority;
  extentX: number;
  extentY: number;
  extentZ: number;
  sequenceIndex: number;
  supportedBy: string[];
  supportRatioPercent: number;
  carriedLoadG: number;
}

export interface CargoSpaceSpec {
  widthMm: number;
  heightMm: number;
  depthMm: number;
  doorWidthMm: number;
  doorHeightMm: number;
  maxPayloadG?: number | null;
}

export interface Plan {
  id: string;
  projectId?: string | null;
  jobId?: string | null;
  candidateIndex: number;
  label: string;
  strategyName: string;
  summary: string;
  totalInstances: number;
  placedCount: number;
  unplacedCount: number;
  usedVolumeMm3: number;
  placedWeightG: number;
  score: ScoreBreakdown;
  warnings: PlanWarning[];
  unplaced: UnplacedItem[];
  placements: PlacedInstance[];
  loadingOrder: string[];
  space: CargoSpaceSpec;
  isManuallyEdited: boolean;
  version: number;
  createdAt: string;
  updatedAt: string;
}

export interface PlacementIssue {
  code: string;
  instanceId?: string | null;
  otherInstanceId?: string | null;
  message: string;
}

export interface PlanValidation {
  isValid: boolean;
  issues: PlacementIssue[];
}

export interface LoadingProgress {
  planId: string;
  loadedInstanceIds: string[];
  updatedAt?: string | null;
}

export interface ShareLink {
  id: string;
  planId: string;
  tokenPrefix: string;
  createdAt: string;
  expiresAt: string;
  revokedAt?: string | null;
}

export interface CreatedShareLink extends Omit<ShareLink, 'revokedAt'> {
  token: string;
}

export interface SharedPlan {
  projectName: string;
  preferredUnits: UnitSystem;
  cargoSpaceName: string;
  plan: Plan;
  expiresAt: string;
}

export interface ExportDocument {
  schema: string;
  exportedAt?: string | null;
  project: { name: string; note?: string | null; preferredUnits: UnitSystem };
  cargoSpace: Omit<CargoSpaceDetail, 'id'>;
  itemTypes: Omit<ItemTypeDetail, 'id' | 'sortOrder' | 'createdAt'>[];
  selectedPlan?: unknown;
}

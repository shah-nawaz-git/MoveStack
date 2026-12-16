import {
  forwardRef,
  useEffect,
  useImperativeHandle,
  useMemo,
  useRef,
  useState,
  type ComponentRef,
} from 'react';
import { Canvas, useFrame, useThree, type ThreeEvent } from '@react-three/fiber';
import { Edges, Grid, Html, OrbitControls } from '@react-three/drei';
import * as THREE from 'three';
import type { PlanViewModel, ViewBox } from './planView';
import styles from './plan.module.css';

export interface PlanSceneHandle {
  resetCamera: () => void;
  /** PNG data URL of the current frame from the deterministic preset camera, or null if unavailable. */
  snapshot: () => string | null;
}

export interface PlanSceneProps {
  model: PlanViewModel;
  visibleIds: ReadonlySet<string> | null;
  selectedId: string | null;
  invalidIds: ReadonlySet<string>;
  showLabels: boolean;
  exploded: boolean;
  editable: boolean;
  reducedMotion: boolean;
  onSelect: (id: string | null) => void;
  onDragStart?: (id: string) => void;
  onDrag?: (id: string, xMm: number, zMm: number) => void;
  onDragEnd?: (id: string, xMm: number, zMm: number) => void;
}

type OrbitControlsImpl = NonNullable<ComponentRef<typeof OrbitControls>>;

const MM = 0.001;
const EXPLODE_FACTOR = 0.35;

function presetCamera(space: PlanViewModel['space']) {
  const w = space.widthMm * MM;
  const h = space.heightMm * MM;
  const d = space.depthMm * MM;
  const radius = Math.max(w, h, d);
  return {
    position: new THREE.Vector3(w / 2 + radius * 0.9, h * 0.9 + radius * 0.6, d + radius * 1.1),
    target: new THREE.Vector3(w / 2, h / 3, d / 2),
  };
}

const materialCache = new Map<string, THREE.MeshStandardMaterial>();
function materialFor(color: string): THREE.MeshStandardMaterial {
  let material = materialCache.get(color);
  if (!material) {
    material = new THREE.MeshStandardMaterial({ color, roughness: 0.65, metalness: 0.05 });
    materialCache.set(color, material);
  }
  return material;
}

function ItemMesh({
  box,
  model,
  geometry,
  selected,
  invalid,
  showLabel,
  exploded,
  editable,
  animateIn,
  onSelect,
  onDragStart,
  onDrag,
  onDragEnd,
}: {
  box: ViewBox;
  model: PlanViewModel;
  geometry: THREE.BoxGeometry;
  selected: boolean;
  invalid: boolean;
  showLabel: boolean;
  exploded: boolean;
  editable: boolean;
  animateIn: boolean;
  onSelect: (id: string) => void;
  onDragStart?: ((id: string) => void) | undefined;
  onDrag?: ((id: string, xMm: number, zMm: number) => void) | undefined;
  onDragEnd?: ((id: string, xMm: number, zMm: number) => void) | undefined;
}) {
  const mesh = useRef<THREE.Mesh>(null);
  const drag = useRef<{
    offset: THREE.Vector3;
    plane: THREE.Plane;
    last: { x: number; z: number };
  } | null>(null);
  const entered = useRef(!animateIn);
  const { space } = model;

  const target = useMemo(() => {
    const centre = new THREE.Vector3(
      (box.x + box.ex / 2) * MM,
      (box.y + box.ey / 2) * MM,
      (box.z + box.ez / 2) * MM,
    );
    if (exploded) {
      const spaceCentre = new THREE.Vector3(
        (space.widthMm / 2) * MM,
        (space.heightMm / 2) * MM,
        (space.depthMm / 2) * MM,
      );
      centre.add(centre.clone().sub(spaceCentre).multiplyScalar(EXPLODE_FACTOR));
    }
    return centre;
  }, [box, exploded, space]);

  useEffect(() => {
    if (!mesh.current) return;
    if (!entered.current) {
      mesh.current.position.set(target.x, target.y + 1.2, target.z);
    } else {
      mesh.current.position.copy(target);
    }
  }, [target]);

  useFrame((_, delta) => {
    const current = mesh.current;
    if (!current) return;
    if (current.position.distanceToSquared(target) < 1e-6) {
      entered.current = true;
      return;
    }
    current.position.lerp(target, Math.min(1, delta * 10));
    if (current.position.distanceToSquared(target) < 1e-6) entered.current = true;
  });

  const pointerDown = (event: ThreeEvent<PointerEvent>) => {
    event.stopPropagation();
    onSelect(box.id);
    if (!editable) return;
    const planeY = box.y * MM;
    const plane = new THREE.Plane(new THREE.Vector3(0, 1, 0), -planeY);
    const hit = new THREE.Vector3();
    if (!event.ray.intersectPlane(plane, hit)) return;
    const origin = new THREE.Vector3(box.x * MM, planeY, box.z * MM);
    drag.current = { offset: hit.clone().sub(origin), plane, last: { x: box.x, z: box.z } };
    (event.target as Element).setPointerCapture(event.pointerId);
    onDragStart?.(box.id);
  };

  const pointerMove = (event: ThreeEvent<PointerEvent>) => {
    if (!drag.current) return;
    event.stopPropagation();
    const hit = new THREE.Vector3();
    if (!event.ray.intersectPlane(drag.current.plane, hit)) return;
    const next = hit.sub(drag.current.offset);
    drag.current.last = { x: Math.round(next.x / MM), z: Math.round(next.z / MM) };
    onDrag?.(box.id, drag.current.last.x, drag.current.last.z);
  };

  const pointerUp = (event: ThreeEvent<PointerEvent>) => {
    if (!drag.current) return;
    event.stopPropagation();
    (event.target as Element).releasePointerCapture(event.pointerId);
    const { last } = drag.current;
    drag.current = null;
    onDragEnd?.(box.id, last.x, last.z);
  };

  return (
    <mesh
      ref={mesh}
      geometry={geometry}
      material={materialFor(box.color)}
      scale={[box.ex * MM, box.ey * MM, box.ez * MM]}
      castShadow
      receiveShadow
      onPointerDown={pointerDown}
      onPointerMove={pointerMove}
      onPointerUp={pointerUp}
      onPointerCancel={pointerUp}
      userData={{ id: box.id }}
    >
      <Edges
        color={invalid ? '#ff6b6b' : selected ? '#38d9f5' : 'rgba(0,0,0,0.55)'}
        lineWidth={invalid || selected ? 2 : 1}
        threshold={15}
      />
      {selected || invalid ? (
        <Edges scale={1.04} color={invalid ? '#ff6b6b' : '#38d9f5'} threshold={15} />
      ) : null}
      {showLabel || selected ? (
        <Html
          position={[0, 0.55, 0]}
          center
          distanceFactor={6}
          zIndexRange={[10, 0]}
          occlude={false}
        >
          <span className={styles.label}>{`${box.sequenceIndex + 1}. ${box.label}`}</span>
        </Html>
      ) : null}
    </mesh>
  );
}

function CargoSpace({ space }: { space: PlanViewModel['space'] }) {
  const w = space.widthMm * MM;
  const h = space.heightMm * MM;
  const d = space.depthMm * MM;
  const dw = space.doorWidthMm * MM;
  const dh = space.doorHeightMm * MM;
  return (
    <group>
      <mesh position={[w / 2, h / 2, d / 2]} renderOrder={-1}>
        <boxGeometry args={[w, h, d]} />
        <meshStandardMaterial
          color="#38d9f5"
          transparent
          opacity={0.05}
          side={THREE.BackSide}
          depthWrite={false}
        />
        <Edges color="#5a6472" />
      </mesh>
      {/* Door outline on the +Z face */}
      <lineSegments position={[w / 2, dh / 2, d + 0.002]}>
        <edgesGeometry args={[new THREE.PlaneGeometry(dw, dh)]} />
        <lineBasicMaterial color="#38d9f5" />
      </lineSegments>
      <Html position={[w / 2, -0.12, d + 0.05]} center distanceFactor={8} zIndexRange={[5, 0]}>
        <span className={styles.label}>door</span>
      </Html>
      <Grid
        position={[w / 2, 0.001, d / 2]}
        args={[w, d]}
        cellSize={0.5}
        sectionSize={1}
        cellColor="#3d454f"
        sectionColor="#5a6472"
        fadeDistance={30}
        infiniteGrid={false}
      />
    </group>
  );
}

function CameraRig({
  space,
  controls,
  handleRef,
}: {
  space: PlanViewModel['space'];
  controls: React.RefObject<OrbitControlsImpl | null>;
  handleRef: React.ForwardedRef<PlanSceneHandle>;
}) {
  const { camera, gl, scene } = useThree();
  const reset = () => {
    const preset = presetCamera(space);
    camera.position.copy(preset.position);
    camera.lookAt(preset.target);
    if (controls.current) {
      controls.current.target.copy(preset.target);
      controls.current.update();
    }
  };
  useEffect(reset, [space.widthMm, space.heightMm, space.depthMm]); // eslint-disable-line react-hooks/exhaustive-deps
  useImperativeHandle(handleRef, () => ({
    resetCamera: reset,
    snapshot: () => {
      try {
        reset();
        gl.render(scene, camera);
        return gl.domElement.toDataURL('image/png');
      } catch {
        return null;
      }
    },
  }));
  return null;
}

/**
 * The 3D plan: proportionate cargo space with transparent walls, door marker, floor grid, one mesh
 * per item (shared geometry, cached materials), selection/invalid outlines and on-demand labels.
 * Loaded lazily; everything outside this file works without WebGL.
 */
export const PlanScene = forwardRef<PlanSceneHandle, PlanSceneProps>(function PlanScene(
  {
    model,
    visibleIds,
    selectedId,
    invalidIds,
    showLabels,
    exploded,
    editable,
    reducedMotion,
    onSelect,
    onDragStart,
    onDrag,
    onDragEnd,
  },
  ref,
) {
  const controls = useRef<OrbitControlsImpl | null>(null);
  const [dragging, setDragging] = useState(false);
  const geometry = useMemo(() => new THREE.BoxGeometry(1, 1, 1), []);
  useEffect(() => () => geometry.dispose(), [geometry]);
  const preset = useMemo(() => presetCamera(model.space), [model.space]);
  const radius = Math.max(model.space.widthMm, model.space.heightMm, model.space.depthMm) * MM;
  const shown = visibleIds ? model.boxes.filter((box) => visibleIds.has(box.id)) : model.boxes;

  return (
    <Canvas
      shadows
      dpr={[1, 1.75]}
      gl={{ antialias: true, preserveDrawingBuffer: true, powerPreference: 'high-performance' }}
      camera={{ position: preset.position.toArray(), fov: 42, near: 0.05, far: 200 }}
      onPointerMissed={() => onSelect(null)}
      frameloop="always"
    >
      <color attach="background" args={['#0e1013']} />
      <hemisphereLight args={['#dfe7ef', '#20262d', 0.7]} />
      <directionalLight
        position={[radius, radius * 2, radius]}
        intensity={1.1}
        castShadow
        shadow-mapSize={[1024, 1024]}
      />
      <CargoSpace space={model.space} />
      {shown.map((box) => (
        <ItemMesh
          key={box.id}
          box={box}
          model={model}
          geometry={geometry}
          selected={box.id === selectedId}
          invalid={invalidIds.has(box.id)}
          showLabel={showLabels}
          exploded={exploded}
          editable={editable}
          animateIn={!reducedMotion}
          onSelect={onSelect}
          onDragStart={(id) => {
            setDragging(true);
            onDragStart?.(id);
          }}
          onDrag={onDrag}
          onDragEnd={(id, x, z) => {
            setDragging(false);
            onDragEnd?.(id, x, z);
          }}
        />
      ))}
      <OrbitControls
        ref={controls}
        enabled={!dragging}
        enableDamping={!reducedMotion}
        target={preset.target}
        minDistance={radius * 0.6}
        maxDistance={radius * 4}
        maxPolarAngle={Math.PI / 2 - 0.02}
        makeDefault
      />
      <CameraRig space={model.space} controls={controls} handleRef={ref} />
    </Canvas>
  );
});

export default PlanScene;

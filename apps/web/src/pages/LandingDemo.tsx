import { useEffect, useMemo, useRef } from 'react';
import { Canvas, useFrame } from '@react-three/fiber';
import { Edges } from '@react-three/drei';
import * as THREE from 'three';

interface DemoBox {
  position: [number, number, number];
  size: [number, number, number];
  color: string;
  delay: number;
}

// A tiny, hand-checked layout in metres (W 1.7 × H 1.7 × D 3.0 van) so the demo shows a real,
// non-overlapping stack rather than random boxes.
const boxes: DemoBox[] = [
  { position: [0.3, 0.225, 0.3], size: [0.6, 0.45, 0.6], color: '#a0714f', delay: 0 },
  { position: [0.9, 0.225, 0.3], size: [0.6, 0.45, 0.6], color: '#a0714f', delay: 0.3 },
  { position: [1.4, 0.225, 0.3], size: [0.45, 0.45, 0.45], color: '#658b6f', delay: 0.6 },
  { position: [0.3, 0.675, 0.3], size: [0.6, 0.45, 0.6], color: '#a0714f', delay: 0.9 },
  { position: [0.9, 0.675, 0.3], size: [0.45, 0.45, 0.45], color: '#658b6f', delay: 1.2 },
  { position: [0.7, 0.375, 1.1], size: [1.4, 0.75, 0.7], color: '#80694d', delay: 1.5 },
  { position: [1.45, 0.45, 1.2], size: [0.6, 0.9, 0.6], color: '#a65f5f', delay: 1.9 },
  { position: [0.75, 0.1, 2.1], size: [1.5, 0.2, 1.0], color: '#4f86c6', delay: 2.3 },
  { position: [0.35, 0.45, 2.1], size: [0.7, 0.5, 0.3], color: '#3f8f91', delay: 2.7 },
  { position: [1.1, 0.45, 2.1], size: [0.7, 0.5, 0.3], color: '#3f8f91', delay: 3.0 },
];

function DroppingBox({ box, clock }: { box: DemoBox; clock: React.RefObject<number> }) {
  const mesh = useRef<THREE.Mesh>(null);
  useFrame(() => {
    const t = Math.max(0, (clock.current ?? 0) - box.delay);
    const progress = Math.min(1, t / 0.6);
    const eased = 1 - Math.pow(1 - progress, 3);
    if (mesh.current) {
      mesh.current.position.set(
        box.position[0],
        box.position[1] + (1 - eased) * 1.4,
        box.position[2],
      );
      mesh.current.visible = t > 0;
    }
  });
  return (
    <mesh ref={mesh} position={box.position} castShadow>
      <boxGeometry args={box.size} />
      <meshStandardMaterial color={box.color} roughness={0.7} />
      <Edges color="rgba(0,0,0,0.5)" />
    </mesh>
  );
}

function Scene({ playing, onDone }: { playing: boolean; onDone: () => void }) {
  const clock = useRef(0);
  const done = useRef(false);
  useFrame((_, delta) => {
    if (!playing) return;
    clock.current += delta;
    if (clock.current > 4.2 && !done.current) {
      done.current = true;
      onDone();
    }
  });
  const group = useRef<THREE.Group>(null);
  useFrame((state) => {
    if (group.current) group.current.rotation.y = Math.sin(state.clock.elapsedTime * 0.25) * 0.25;
  });
  return (
    <group ref={group} position={[-0.85, -0.6, -1.5]}>
      <mesh position={[0.85, 0.85, 1.5]}>
        <boxGeometry args={[1.7, 1.7, 3]} />
        <meshStandardMaterial
          color="#38d9f5"
          transparent
          opacity={0.06}
          side={THREE.BackSide}
          depthWrite={false}
        />
        <Edges color="#5a6472" />
      </mesh>
      <lineSegments position={[0.85, 0.75, 3.002]}>
        <edgesGeometry args={[new THREE.PlaneGeometry(1.5, 1.5)]} />
        <lineBasicMaterial color="#38d9f5" />
      </lineSegments>
      <gridHelper args={[3, 6, '#3d454f', '#2c323b']} position={[0.85, 0.001, 1.5]} />
      {boxes.map((box, index) => (
        <DroppingBox key={index} box={box} clock={clock} />
      ))}
    </group>
  );
}

/** Lazy landing animation: a few boxes load themselves into a transparent van. Pure decoration. */
export default function LandingDemo({ playing, onDone }: { playing: boolean; onDone: () => void }) {
  const camera = useMemo(
    () => ({ position: [2.6, 1.6, 4.2] as [number, number, number], fov: 40 }),
    [],
  );
  useEffect(() => () => undefined, []);
  return (
    <Canvas
      camera={camera}
      dpr={[1, 1.5]}
      gl={{ antialias: true, powerPreference: 'low-power' }}
      shadows
      frameloop="always"
    >
      <color attach="background" args={['#0e1013']} />
      <hemisphereLight args={['#dfe7ef', '#20262d', 0.8]} />
      <directionalLight position={[3, 5, 3]} intensity={1} castShadow />
      <Scene playing={playing} onDone={onDone} />
    </Canvas>
  );
}

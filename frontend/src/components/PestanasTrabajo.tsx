// Pestañas de trabajo (estilo B): cada pantalla que se abre queda como una pestaña arriba y SIGUE VIVA al pasar a
// otra: la lista con sus filtros, la ficha a medio editar o el informe con su periodo están igual al volver. La
// lista y sus fichas comparten pestaña (Clientes muestra la lista o la ficha abierta, con su nombre). Una pestaña
// que no se ha visto desde que se cargó la página no se monta hasta que se elige. Se guardan en la sesión.
import { createContext, memo, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { matchRoutes, useLocation, useNavigate, useRoutes, type RouteObject } from "react-router-dom";
import { baseDeRuta, nombreDePantalla } from "../lib/navegacion";

export interface PestanaTrabajo {
  /** Pantalla de la pestaña («/clientes»): la lista y sus fichas van en la misma. */
  clave: string;
  /** Dirección que se ve en ella, con su consulta (/clientes/c1?pestana=bancos). */
  destino: string;
}

export interface VistaPestana extends PestanaTrabajo {
  titulo: string;
  /** Muestra una ficha (cliente, proveedor…) y no la lista. */
  ficha: boolean;
}

const CLAVE = "pestanasTrabajo";
const MAXIMO = 10;
const MAX_TITULOS = 60;

const rutaDe = (destino: string) => destino.split("?")[0];
const esFicha = (destino: string) => rutaDe(destino).split("/").filter(Boolean).length > 1;

interface Guardado {
  pestanas: PestanaTrabajo[];
  /** Nombre de cada ficha visitada (por su ruta), para rotular su pestaña. */
  titulos: Record<string, string>;
}

function leer(): Guardado {
  try {
    const v = JSON.parse(sessionStorage.getItem(CLAVE) ?? "null") as Partial<Guardado> | null;
    const pestanas = Array.isArray(v?.pestanas) ? v.pestanas.filter((p) => p && typeof p.clave === "string" && typeof p.destino === "string") : [];
    const titulos = v?.titulos && typeof v.titulos === "object" ? v.titulos : {};
    return { pestanas, titulos };
  } catch {
    return { pestanas: [], titulos: {} };
  }
}

interface Contexto {
  pestanas: VistaPestana[];
  /** Clave de la pestaña que se ve (null en una dirección que no es de ninguna pantalla). */
  activa: string | null;
  cerrar: (clave: string) => void;
  /** Adónde lleva una entrada del menú: a la ficha abierta en la pestaña de esa pantalla, si la hay. */
  destinoDe: (a: string) => string;
  titular: (ruta: string, titulo: string) => void;
}

const ContextoPestanas = createContext<Contexto | null>(null);
const ContextoMontadas = createContext<string[]>([]);

/** La pestaña en la que se pinta una pantalla: su ruta y si es la que se ve. */
interface ContextoDePestana {
  ruta: string;
  visible: boolean;
}
const ContextoPestana = createContext<ContextoDePestana | null>(null);

export function ProveedorPestanas({ rutas, children }: { rutas: RouteObject[]; children: ReactNode }) {
  const { pathname, search } = useLocation();
  const navegar = useNavigate();
  const [guardado, setGuardado] = useState<Guardado>(leer);
  const [montadas, setMontadas] = useState<string[]>([]);
  const valida = useMemo(() => (matchRoutes(rutas, pathname)?.length ?? 0) > 0, [rutas, pathname]);
  const activa = valida ? baseDeRuta(pathname) : null;
  const destinoActual = pathname + search;

  // La pestaña de la dirección actual siempre está y lleva la dirección de ahora (ya en este mismo pintado).
  const lista = useMemo(() => {
    let l = guardado.pestanas;
    if (!activa) return l;
    const i = l.findIndex((p) => p.clave === activa);
    if (i >= 0) return l[i].destino === destinoActual ? l : l.map((p, j) => (j === i ? { ...p, destino: destinoActual } : p));
    l = [...l, { clave: activa, destino: destinoActual }];
    // Si hay demasiadas, se cierra la más antigua (nunca la actual).
    while (l.length > MAXIMO) {
      const vieja = l.findIndex((p) => p.clave !== activa);
      l = l.filter((_, j) => j !== vieja);
    }
    return l;
  }, [guardado.pestanas, activa, destinoActual]);

  useEffect(() => {
    if (lista !== guardado.pestanas) setGuardado((g) => ({ ...g, pestanas: lista }));
  }, [lista, guardado.pestanas]);

  useEffect(() => {
    if (activa && !montadas.includes(activa)) setMontadas((m) => (m.includes(activa) ? m : [...m, activa]));
  }, [activa, montadas]);

  useEffect(() => {
    try {
      sessionStorage.setItem(CLAVE, JSON.stringify(guardado));
    } catch {
      /* almacenamiento no disponible */
    }
  }, [guardado]);

  const cerrar = useCallback(
    (clave: string) => {
      const i = lista.findIndex((p) => p.clave === clave);
      if (i < 0) return;
      const resto = lista.filter((p) => p.clave !== clave);
      setGuardado((g) => ({ ...g, pestanas: resto }));
      setMontadas((m) => m.filter((x) => x !== clave));
      // Al cerrar la que se está viendo, se pasa a la de al lado (o al panel si no queda ninguna).
      if (clave === activa) {
        const vecina = resto[Math.min(i, resto.length - 1)];
        navegar(vecina ? vecina.destino : "/inicio");
      }
    },
    [lista, activa, navegar],
  );

  // Con una ficha abierta en esa pestaña, la entrada del menú vuelve a la ficha (no se pierde lo que se edita);
  // si no, lleva a la entrada tal cual (p. ej. «Modelos oficiales» o «Catálogo de informes» en la misma pestaña).
  const destinoDe = useCallback(
    (a: string) => {
      if (a.includes("?")) return a;
      const p = lista.find((x) => x.clave === a);
      return p && esFicha(p.destino) ? p.destino : a;
    },
    [lista],
  );

  const titular = useCallback((ruta: string, titulo: string) => {
    if (!esFicha(ruta) || !titulo) return;
    setGuardado((g) => {
      if (g.titulos[ruta] === titulo) return g;
      const titulos = { ...g.titulos, [ruta]: titulo };
      const claves = Object.keys(titulos);
      for (const k of claves.slice(0, Math.max(0, claves.length - MAX_TITULOS))) delete titulos[k];
      return { ...g, titulos };
    });
  }, []);

  const pestanas = useMemo<VistaPestana[]>(
    () =>
      lista.map((p) => {
        const ruta = rutaDe(p.destino);
        const ficha = esFicha(p.destino);
        const titulo = ficha ? (guardado.titulos[ruta] ?? (ruta.endsWith("/nuevo") ? "Alta" : "Ficha")) : nombreDePantalla(p.destino);
        return { ...p, titulo, ficha };
      }),
    [lista, guardado.titulos],
  );

  const valor = useMemo(() => ({ pestanas, activa, cerrar, destinoDe, titular }), [pestanas, activa, cerrar, destinoDe, titular]);
  return (
    <ContextoPestanas.Provider value={valor}>
      <ContextoMontadas.Provider value={montadas}>{children}</ContextoMontadas.Provider>
    </ContextoPestanas.Provider>
  );
}

export const usePestanasTrabajo = () => useContext(ContextoPestanas);

/** Las pantallas de las pestañas: se ve la activa; las demás siguen montadas, ocultas, con su estado. */
export function PantallasDeTrabajo({ rutas }: { rutas: RouteObject[] }) {
  const ctx = useContext(ContextoPestanas);
  const montadas = useContext(ContextoMontadas);
  if (!ctx) return null;
  return (
    <>
      {ctx.pestanas
        .filter((p) => p.clave === ctx.activa || montadas.includes(p.clave))
        .map((p) => (
          <PestanaMontada key={p.clave} rutas={rutas} destino={p.destino} visible={p.clave === ctx.activa} />
        ))}
    </>
  );
}

const PestanaMontada = memo(function PestanaMontada({ rutas, destino, visible }: { rutas: RouteObject[]; destino: string; visible: boolean }) {
  const valor = useMemo(() => ({ ruta: rutaDe(destino), visible }), [destino, visible]);
  return (
    <ContextoPestana.Provider value={valor}>
      <div className="pantalla-pestana" hidden={!visible}>
        <Pantalla rutas={rutas} ubicacion={destino} />
      </div>
    </ContextoPestana.Provider>
  );
});

function Pantalla({ rutas, ubicacion }: { rutas: RouteObject[]; ubicacion: string }) {
  return useRoutes(rutas, ubicacion);
}

/** Si la pantalla es la que se ve (fuera del Shell, siempre): los atajos de teclado solo actúan en ella. */
export function usePestanaVisible(): boolean {
  return useContext(ContextoPestana)?.visible ?? true;
}

/** Pone el nombre de la ficha a su pestaña de trabajo (no hace nada fuera del Shell). */
export function useTituloPestana(titulo: string) {
  const titular = useContext(ContextoPestanas)?.titular;
  const ruta = useContext(ContextoPestana)?.ruta;
  useEffect(() => {
    if (titular && ruta && titulo) titular(ruta, titulo);
  }, [titular, ruta, titulo]);
}

// Fichas con su propia dirección: /clientes/{id}, /clientes/nuevo, /proveedores/{id}… La lista guarda qué ficha
// tiene abierta y este puente la sincroniza con la URL en los dos sentidos: al abrir o cerrar cambia la dirección
// (y queda en el historial), y al cambiar la dirección (atrás/adelante, un enlace, una pestaña de trabajo, Ctrl K)
// abre o cierra la ficha. Las pantallas siguen funcionando sueltas, sin router (pruebas): allí no hace nada.
import { useCallback, useContext, useEffect, useRef, useState } from "react";
import { UNSAFE_LocationContext, UNSAFE_NavigationContext, useInRouterContext, useLocation, useNavigate, useParams } from "react-router-dom";
import type { FichaComoPagina } from "../components/Ficha";
import { dentroDeMarco } from "./marco";

/** Parámetros de la consulta de la dirección actual; vacíos fuera de un router. */
export function useConsulta(): URLSearchParams {
  const contexto = useContext(UNSAFE_LocationContext) as { location?: { search?: string } } | null;
  return new URLSearchParams(contexto?.location?.search ?? "");
}

/** Lleva a otra pantalla («/productos/{id}»). Undefined donde no hay a dónde ir: fuera de un router (pruebas) y en una ficha abierta dentro de la interfaz clásica, que metería la aplicación entera en su marco. */
export function useIr(): ((ruta: string) => void) | undefined {
  const contexto = useContext(UNSAFE_NavigationContext) as { basename: string; navigator: { push: (ruta: string) => void } } | null;
  if (!contexto || dentroDeMarco()) return undefined;
  const base = contexto.basename.replace(/\/$/, "");
  return (ruta) => contexto.navigator.push(base + ruta);
}

/** Deja lo elegido en la dirección, sin añadir un paso al historial: al volver atrás la lista sigue como estaba. Fuera de un router no hace nada. */
export function useAnotarConsulta(consulta: string) {
  const navegacion = useContext(UNSAFE_NavigationContext) as { basename: string; navigator: { replace: (ruta: string) => void } } | null;
  const lugar = useContext(UNSAFE_LocationContext) as { location?: { pathname: string; search: string } } | null;
  const actual = useRef(lugar?.location);
  actual.current = lugar?.location;
  useEffect(() => {
    if (!navegacion || !actual.current || actual.current.search === consulta) return;
    navegacion.navigator.replace(navegacion.basename.replace(/\/$/, "") + actual.current.pathname + consulta);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [consulta]);
}

interface Props {
  /** Ruta de la lista («/clientes»). */
  base: string;
  /** Ficha abierta: su id, «nuevo» en un alta, o null si se ve la lista. */
  abierta: string | null;
  /**
   * La dirección pide otra ficha (id, «nuevo») o la lista (null), con su consulta (?pestana=…). Si el registro no
   * existe, `aLaLista` devuelve la dirección a la lista sin dejar la ficha fallida en el historial.
   */
  alCambiarRuta: (id: string | null, consulta: URLSearchParams, aLaLista: () => void) => void;
}

function Puente({ base, abierta, alCambiarRuta }: Props) {
  const { id } = useParams();
  const { search } = useLocation();
  const navegar = useNavigate();
  const anterior = useRef(abierta);
  const aviso = useRef(alCambiarRuta);
  aviso.current = alCambiarRuta;

  // Estado → dirección: solo cuando cambia la ficha abierta (al montar manda la dirección).
  useEffect(() => {
    if (anterior.current === abierta) return;
    anterior.current = abierta;
    if ((abierta ?? null) === (id ?? null)) return;
    // Al guardar un alta se pasa a su ficha: con qué se empezó (?pedido=…) ya no dice nada.
    navegar(abierta ? `${base}/${abierta}${id === "nuevo" ? "" : search}` : base, id === "nuevo" && abierta ? { replace: true } : undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [abierta]);

  // Dirección → estado (también al montar, para un enlace directo a la ficha).
  useEffect(() => {
    aviso.current(id ?? null, new URLSearchParams(search), () => navegar(base, { replace: true }));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id]);

  return null;
}

/** Sincroniza la ficha abierta de una lista con la dirección; fuera de un router no hace nada. */
export function RutaFicha(props: Props) {
  return useInRouterContext() ? <Puente {...props} /> : null;
}

/** Ficha abierta desde una lista: el registro (null = alta), un número de apertura y la consulta con que se abrió. */
export interface FichaDeLista<T> {
  registro: T | null;
  apertura: number;
  consulta: URLSearchParams;
}

interface Opciones<T> {
  /** Trae un registro que no está en la lista (de baja, filtrado): para un enlace directo. */
  cargar: (id: string) => Promise<T | null | undefined>;
  /** Completa el registro antes de abrirlo (la lista no trae todo lo de la ficha). */
  completar?: (registro: T) => Promise<T | null | undefined>;
  /** No se pudo abrir (no existe o falló la carga). */
  alFallar?: (mensaje: string) => void;
}

/**
 * Estado de la ficha de una lista, con su dirección y la navegación por registros: `ruta` va a <RutaFicha>,
 * `navegacion(filas)` a <FichaEnPagina> (anterior/siguiente sobre las filas que se ven en la lista).
 */
export function useFichaDeLista<T extends { id: string }>(lista: T[] | null, { cargar, completar, alFallar }: Opciones<T>) {
  const [ficha, setFicha] = useState<FichaDeLista<T> | null>(null);
  const actual = useRef(ficha);
  actual.current = ficha;
  const pendiente = useRef<{ id: string; consulta: URLSearchParams; aLaLista: () => void } | null>(null);
  const opciones = useRef({ cargar, completar, alFallar });
  opciones.current = { cargar, completar, alFallar };

  const mostrar = useCallback((registro: T | null, consulta = new URLSearchParams()) => {
    setFicha((f) => ({ registro, consulta, apertura: (f?.apertura ?? 0) + 1 }));
  }, []);

  const abrir = useCallback(
    (registro: T | null, consulta?: URLSearchParams) => {
      const { completar: completarlo, alFallar: fallo } = opciones.current;
      if (!registro || !completarlo) return mostrar(registro, consulta);
      completarlo(registro)
        .then((completo) => mostrar(completo ?? registro, consulta))
        .catch((e: Error) => fallo?.(e.message || "No se pudo abrir la ficha."));
    },
    [mostrar],
  );

  const cerrar = useCallback(() => {
    pendiente.current = null;
    setFicha(null);
  }, []);

  // Un enlace directo puede llegar antes que la lista: se resuelve cuando esté.
  const resolver = useCallback(() => {
    const p = pendiente.current;
    if (!p || lista === null) return;
    pendiente.current = null;
    const enLista = lista.find((x) => x.id === p.id);
    if (enLista) return abrir(enLista, p.consulta);
    const noEsta = (mensaje: string) => {
      opciones.current.alFallar?.(mensaje);
      p.aLaLista();
    };
    opciones.current
      .cargar(p.id)
      .then((r) => (r ? abrir(r, p.consulta) : noEsta("No se encuentra ese registro.")))
      .catch((e: Error) => noEsta(e.message || "No se encuentra ese registro."));
  }, [lista, abrir]);
  useEffect(resolver, [resolver]);

  const alCambiarRuta = useCallback(
    (id: string | null, consulta: URLSearchParams, aLaLista: () => void) => {
      const f = actual.current;
      if (id === null) return cerrar();
      if (id === "nuevo") {
        pendiente.current = null;
        if (!(f && f.registro === null)) mostrar(null, consulta);
        return;
      }
      if (f?.registro?.id === id) return;
      pendiente.current = { id, consulta, aLaLista };
      resolver();
    },
    [cerrar, mostrar, resolver],
  );

  /** Anterior / siguiente y posición del registro abierto entre las filas visibles de la lista. */
  const navegacion = (filas: T[]): FichaComoPagina => {
    const id = ficha?.registro?.id;
    const i = id ? filas.findIndex((x) => x.id === id) : -1;
    if (i < 0) return {};
    return {
      anterior: i > 0 ? () => abrir(filas[i - 1]) : undefined,
      siguiente: i < filas.length - 1 ? () => abrir(filas[i + 1]) : undefined,
      posicion: `${i + 1} de ${filas.length}`,
    };
  };

  const ruta = { abierta: ficha ? (ficha.registro?.id ?? "nuevo") : null, alCambiarRuta };
  return { ficha, abrir, cerrar, ruta, navegacion };
}

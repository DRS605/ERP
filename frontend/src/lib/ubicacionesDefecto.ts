// Dónde se guarda un artículo en cada almacén si la entrada no lo dice: su ubicación habitual, y la de lo que sirve un
// proveedor si va a otro sitio. Lo que no pone el artículo lo hereda de su familia. Es de la empresa activa.
import { useEffect, useRef, useState } from "react";
import { leerAlmacenes } from "./almacenes";
import { nuevaClave } from "./articulos";
import { api } from "./cliente";
import { ubicacionesDeEntrada, type Almacen, type Ubicacion } from "./movimientosStock";
import { sesion } from "./sesion";

/** Una regla guardada, como la da la API. */
export interface UbicacionDefecto {
  id: string;
  almacenId: string;
  almacenNombre: string;
  ubicacionId: string;
  ubicacionCodigo: string;
  ubicacionNombre?: string | null;
  proveedorId: string | null;
  /** La familia que la pone; null si es del artículo. */
  familiaId: string | null;
}
export interface UbicacionesDefecto { propias: UbicacionDefecto[]; heredadas: UbicacionDefecto[] }

export interface FilaUbicacion { clave: string; almacenId: string; ubicacionId: string; proveedorId: string }

const VACIAS: UbicacionesDefecto = { propias: [], heredadas: [] };
const esLista = (u: unknown): u is UbicacionesDefecto => Array.isArray((u as UbicacionesDefecto | null)?.propias);

/** Las ubicaciones por defecto de un artículo o una familia; vacías si no se pueden leer. */
export const leerUbicaciones = (recurso: "productos" | "familias", id: string): Promise<UbicacionesDefecto> =>
  api.get<UbicacionesDefecto>(`/inventario/ubicaciones-defecto/${recurso}/${id}`).then((u) => (esLista(u) ? u : VACIAS));

export const filasUbicaciones = (propias: UbicacionDefecto[]): FilaUbicacion[] =>
  propias.map((r) => ({ clave: nuevaClave(), almacenId: r.almacenId, ubicacionId: r.ubicacionId, proveedorId: r.proveedorId ?? "" }));

const cuerpo = (filas: FilaUbicacion[]) => filas.map((f) => ({ almacenId: f.almacenId, ubicacionId: f.ubicacionId, proveedorId: f.proveedorId || null }));

/** Qué falta o se repite, o null si se pueden guardar. */
export function revisarUbicaciones(filas: FilaUbicacion[], almacenes: Almacen[]): string | null {
  const nombre = (id: string) => almacenes.find((a) => a.id === id)?.nombre ?? "el almacén";
  const vistas = new Set<string>();
  for (const f of filas) {
    if (!f.ubicacionId) return `Selecciona la ubicación de ${nombre(f.almacenId)}, o quita la línea.`;
    const clave = `${f.almacenId}|${f.proveedorId}`;
    if (vistas.has(clave)) return `Ubicación duplicada para ${nombre(f.almacenId)}${f.proveedorId ? " y el mismo proveedor" : ""}. Elimina una.`;
    vistas.add(clave);
  }
  return null;
}

/** Las heredadas que siguen contando con lo que hay escrito: una propia para todos tapa las de su almacén; una de un proveedor, solo la suya. */
export const heredadasVigentes = (heredadas: UbicacionDefecto[], filas: Pick<FilaUbicacion, "almacenId" | "proveedorId">[]) =>
  heredadas.filter((h) => !filas.some((f) => f.almacenId === h.almacenId && (!f.proveedorId || f.proveedorId === h.proveedorId)));

/** Lo que hereda quien cuelga de esta familia: lo de ella y lo que ella misma hereda. */
export const heredadasDe = (u: UbicacionesDefecto): UbicacionDefecto[] => [...u.propias, ...u.heredadas];

/** La habitual de un almacén, venga de quien venga la mercancía. */
export const habitualEn = (u: UbicacionesDefecto | null, almacenId: string) =>
  u && [...u.propias, ...u.heredadas].find((r) => r.almacenId === almacenId && !r.proveedorId);

interface Opciones {
  recurso: "productos" | "familias";
  /** Artículo o familia; sin él (un alta) solo se ve lo que heredará. */
  id?: string;
  /** En un alta copiada, de quién se copian. */
  copiaDe?: string;
  /** Familia de la que hereda en el formulario, y la que tiene guardada (si cambia, cambia lo que se hereda). */
  familiaId?: string;
  familiaGuardada?: string | null;
}

/** Estado de las ubicaciones por defecto en una ficha: lo leído, lo escrito y cómo se guarda. */
export function useUbicacionesDefecto({ recurso, id, copiaDe, familiaId, familiaGuardada }: Opciones) {
  const ve = sesion.tienePermiso("inventario.leer");
  const [leidas, setLeidas] = useState<UbicacionesDefecto | null>(null);
  const [fallo, setFallo] = useState(false);
  const [filas, setFilasLeidas] = useState<FilaUbicacion[]>([]);
  // Lo escrito se conserva aunque la lectura llegue después.
  const editado = useRef(false);
  const [deFamilia, setDeFamilia] = useState<UbicacionDefecto[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);

  useEffect(() => {
    if (!ve) return;
    void leerAlmacenes().then(setAlmacenes);
    api.get<Ubicacion[]>("/inventario/ubicaciones").then((l) => setUbicaciones(Array.isArray(l) ? ubicacionesDeEntrada(l) : [])).catch(() => setUbicaciones([]));
  }, [ve]);

  useEffect(() => {
    const deQuien = id ?? copiaDe;
    if (!ve || !deQuien) return;
    let vigente = true;
    setFallo(false);
    leerUbicaciones(recurso, deQuien)
      .then((u) => {
        if (!vigente) return;
        if (id) setLeidas(u);
        if (!editado.current) setFilasLeidas(filasUbicaciones(u.propias));
      })
      .catch(() => vigente && setFallo(!!id));
    return () => {
      vigente = false;
    };
  }, [ve, recurso, id, copiaDe]);

  const otraFamilia = !id || (familiaId ?? "") !== (familiaGuardada ?? "");
  useEffect(() => {
    setDeFamilia([]);
    if (!ve || !otraFamilia || !familiaId) return;
    let vigente = true;
    leerUbicaciones("familias", familiaId).then((u) => vigente && setDeFamilia(heredadasDe(u))).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [ve, otraFamilia, familiaId]);

  const cambia = JSON.stringify(cuerpo(filas)) !== JSON.stringify(cuerpo(filasUbicaciones(leidas?.propias ?? [])));
  const conUbicaciones = almacenes.filter((a) => ubicaciones.some((u) => u.almacenId === a.id));
  return {
    ve,
    puede: sesion.tienePermiso("inventario.gestionar"),
    fallo,
    cargando: ve && !!id && !leidas && !fallo,
    filas,
    setFilas(nuevas: FilaUbicacion[]) {
      editado.current = true;
      setFilasLeidas(nuevas);
    },
    // Al guardar, la API ya no da las que tapan las propias: si se quita una sin guardar, se vuelven a ver al releer.
    heredadas: heredadasVigentes(otraFamilia ? deFamilia : leidas?.heredadas ?? [], filas),
    /** Los almacenes en los que se puede elegir: los que tienen ubicaciones. */
    almacenes: conUbicaciones,
    ubicaciones,
    revisar: () => (cambia ? revisarUbicaciones(filas, almacenes) : null),
    async guardar(idGuardado: string) {
      if (!cambia || fallo) return;
      const u = await api.put<UbicacionesDefecto>(`/inventario/ubicaciones-defecto/${recurso}/${idGuardado}`, { reglas: cuerpo(filas) });
      if (!esLista(u)) return;
      editado.current = false;
      setLeidas(u);
      setFilasLeidas(filasUbicaciones(u.propias));
    },
  };
}
export type EstadoUbicaciones = ReturnType<typeof useUbicacionesDefecto>;

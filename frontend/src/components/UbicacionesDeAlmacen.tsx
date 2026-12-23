import { useCallback, useEffect, useMemo, useState } from "react";
import {
  cuantasUbicaciones, nombreTipoUbicacion, type AccionUbicaciones, type AlmacenCompleto, type UbicacionCompleta, type UbicacionOcupada,
} from "../lib/almacenes";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import { useToast } from "../lib/toast";
import { Confirmacion } from "./BajaTercero";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { DialogoMotivo } from "./DialogoMotivo";
import { EtiquetasUbicaciones } from "./EtiquetasUbicaciones";
import { FichaUbicacion } from "./FichaUbicacion";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { SerieDeUbicaciones } from "./SerieDeUbicaciones";

interface Props {
  almacen: AlmacenCompleto;
  puede: boolean;
  /** Ha cambiado cuántas hay o cómo están. */
  onCambio: (cuantas: number) => void;
}

type Dialogo = { tipo: "ficha"; ubicacion: UbicacionCompleta | null } | { tipo: "serie" } | { tipo: "etiquetas" } | { tipo: "accion"; accion: AccionUbicaciones } | { tipo: "error"; mensaje: string };

const HECHO: Record<AccionUbicaciones, [string, string]> = {
  Bloquear: ["bloqueada", "bloqueadas"], Desbloquear: ["desbloqueada", "desbloqueadas"], Activar: ["reactivada", "reactivadas"], Desactivar: ["dada de baja", "dadas de baja"], Eliminar: ["eliminada", "eliminadas"],
};
const de = (n: number, tope: number | null) => (tope ? `${cantidad(n)} de ${cantidad(tope)}` : cantidad(n));

/** Pestaña «Ubicaciones» del almacén: dónde se guarda, cuánto hay en cada sitio y si pasa de lo que aguanta. Se crean de una en una o en serie. */
export function UbicacionesDeAlmacen({ almacen, puede, onCambio }: Props) {
  const toast = useToast();
  const [lista, setLista] = useState<UbicacionOcupada[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const ruta = `/inventario/almacenes/${almacen.id}/ubicaciones`;

  const cargar = useCallback(
    () => api.get<UbicacionOcupada[]>(ruta).then((l) => { const todas = Array.isArray(l) ? l : []; setLista(todas); setError(""); return todas; }).catch((e: Error) => { setError(e.message); return null; }),
    [ruta],
  );
  useEffect(() => void cargar(), [cargar]);

  function hecho(mensaje: string) {
    toast(mensaje, "ok");
    setDialogo(null);
    setElegidas(new Set());
    void cargar().then((l) => l && onCambio(l.length));
  }
  async function aplicar(accion: AccionUbicaciones, motivo?: string) {
    const r = await api.post<{ ubicaciones: number }>("/inventario/ubicaciones/acciones", { ubicaciones: [...elegidas], accion, motivo: motivo ?? null });
    const n = r?.ubicaciones ?? elegidas.size;
    hecho(`${n.toLocaleString("es-ES")} ${HECHO[accion][n === 1 ? 0 : 1]}.`);
  }
  const ya = (accion: AccionUbicaciones) => aplicar(accion).catch((e: Error) => setDialogo({ tipo: "error", mensaje: e.message }));

  const filas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return (lista ?? []).filter(({ ubicacion: u }) => (verBajas || u.activa)
      && (!q || [u.codigo, u.nombre, u.zona, u.pasillo, nombreTipoUbicacion(u.tipo)].some((t) => (t ?? "").toLowerCase().includes(q))));
  }, [lista, busqueda, verBajas]);
  const bajas = (lista ?? []).filter((f) => !f.ubicacion.activa).length;

  const columnas = useMemo<Columna<UbicacionOcupada>[]>(() => {
    const todas = (lista ?? []).map((f) => f.ubicacion);
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    const tramo = (clave: "zona" | "pasillo" | "estanteria" | "altura" | "hueco", titulo: string): Columna<UbicacionOcupada>[] =>
      todas.some((u) => u[clave]) ? [{ clave, titulo, render: (f) => f.ubicacion[clave] }] : [];
    return [
      {
        clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={v.map((f) => f.ubicacion.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas las ubicaciones" />,
        // Marcar una no abre su ficha.
        render: (f) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[f.ubicacion.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${f.ubicacion.codigo}`} /></span>,
      },
      {
        clave: "codigo", titulo: "Ubicación", valor: (f) => f.ubicacion.codigo,
        render: ({ ubicacion: u }) => (
          <>
            <strong className="mono">{u.codigo}</strong>
            {u.id === almacen.ubicacionEntradaId && <span className="pill info marca-baja">Entrada</span>}
            {u.bloqueada && <span className="pill err marca-baja" title={u.motivoBloqueo ?? undefined}>Bloqueada</span>}
            {!u.activa && <span className="pill marca-baja">De baja</span>}
            {u.nombre && u.nombre !== u.codigo && <span className="dato-menor">{u.nombre}</span>}
          </>
        ),
      },
      { clave: "tipo", titulo: "Tipo", filtro: "opciones", render: (f) => nombreTipoUbicacion(f.ubicacion.tipo) },
      ...tramo("zona", "Zona"), ...tramo("pasillo", "Pasillo"), ...tramo("estanteria", "Estantería"), ...tramo("altura", "Altura"), ...tramo("hueco", "Hueco"),
      ...(todas.some((u) => u.ordenPicking != null) ? [{ clave: "orden", titulo: "Recorrido", numerica: true, valor: (f: UbicacionOcupada) => f.ubicacion.ordenPicking, render: (f: UbicacionOcupada) => f.ubicacion.ordenPicking }] : []),
      { clave: "articulos", titulo: "Artículos", numerica: true, valor: (f) => f.articulos, render: (f) => f.articulos || "" },
      {
        clave: "kilos", titulo: "Kilos", numerica: true, valor: (f) => f.kilos,
        render: (f) => (f.kilos > 0 || f.ubicacion.cargaMaximaKg != null) && <span className={f.sobrecargada ? "neg" : undefined}>{de(f.kilos, f.ubicacion.cargaMaximaKg)}</span>,
      },
      ...((lista ?? []).some((f) => f.metros > 0 || f.ubicacion.volumenM3 != null) ? [{ clave: "metros", titulo: "m³", numerica: true, valor: (f: UbicacionOcupada) => f.metros, render: (f: UbicacionOcupada) => (f.metros > 0 || f.ubicacion.volumenM3 != null) && de(f.metros, f.ubicacion.volumenM3) }] : []),
    ];
  }, [lista, elegidas, almacen.ubicacionEntradaId]);
  const tabla = useTabla(columnas, filas);

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!lista) return <p className="vacio-ficha">Cargando…</p>;

  const marcadas = lista.filter((f) => elegidas.has(f.ubicacion.id)).map((f) => f.ubicacion);
  const sobrecargadas = lista.filter((f) => f.sobrecargada).length;
  return (
    <>
      <div className="cabecera-lista">
        {lista.length > 0 ? <input className="buscador" type="search" aria-label="Buscar ubicaciones" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} /> : <span />}
        <div className="acciones-lista">
          {(bajas > 0 || verBajas) && (
            <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
              {verBajas ? "Mostrando las de baja" : "Incluir las de baja"} <span className="cuenta">{bajas}</span>
            </button>
          )}
          {lista.length > 0 && <button type="button" className="btn small secondary" onClick={() => setDialogo({ tipo: "etiquetas" })}>Etiquetas</button>}
          {puede && <button type="button" className="btn small secondary" onClick={() => setDialogo({ tipo: "serie" })}>Crear varias</button>}
          {puede && <button type="button" className="btn small" onClick={() => setDialogo({ tipo: "ficha", ubicacion: null })}>+ Nueva ubicación</button>}
        </div>
      </div>
      {sobrecargadas > 0 && <p className="aviso" role="note">{sobrecargadas === 1 ? "Una ubicación pasa" : `${cuantasUbicaciones(sobrecargadas)} pasan`} de los kilos o los metros que aguanta.</p>}
      {marcadas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con las ubicaciones elegidas">
          <strong>{cuantasUbicaciones(marcadas.length)}</strong>
          <button type="button" className="btn small secondary" onClick={() => setDialogo({ tipo: "etiquetas" })}>Etiquetas</button>
          {puede && (
            <>
              {marcadas.some((u) => !u.bloqueada) && <button type="button" className="btn small secondary" onClick={() => setDialogo({ tipo: "accion", accion: "Bloquear" })}>Bloquear</button>}
              {marcadas.some((u) => u.bloqueada) && <button type="button" className="btn small secondary" onClick={() => void ya("Desbloquear")}>Desbloquear</button>}
              {marcadas.some((u) => u.activa) && <button type="button" className="btn small secondary" onClick={() => setDialogo({ tipo: "accion", accion: "Desactivar" })}>Dar de baja</button>}
              {marcadas.some((u) => !u.activa) && <button type="button" className="btn small secondary" onClick={() => void ya("Activar")}>Reactivar</button>}
              <button type="button" className="btn small terciario peligro" onClick={() => setDialogo({ tipo: "accion", accion: "Eliminar" })}>Eliminar</button>
            </>
          )}
          <button type="button" className="btn small terciario" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      {lista.length === 0
        ? <p className="vacio-ficha">Sin ubicaciones, la mercancía va directa al almacén. Crea una a una las que haya, o un pasillo entero de una vez.</p>
        : <DataTable tabla={tabla} nombres={["ubicación", "ubicaciones"]} exportarComo={`ubicaciones-${almacen.codigo}`} claveFila={(f) => f.ubicacion.id} onFila={(f) => setDialogo({ tipo: "ficha", ubicacion: f.ubicacion })}
            vacio={busqueda ? "Ninguna coincide con la búsqueda." : "Están todas de baja."} />}

      {dialogo?.tipo === "ficha" && (
        <FichaUbicacion almacenId={almacen.id} ubicacion={dialogo.ubicacion} puede={puede} onCerrar={() => setDialogo(null)} onGuardada={(codigo) => hecho(dialogo.ubicacion ? "Ubicación guardada." : `Ubicación ${codigo} dada de alta.`)} />
      )}
      {dialogo?.tipo === "serie" && <SerieDeUbicaciones almacenId={almacen.id} onCerrar={() => setDialogo(null)} onCreadas={(n) => hecho(`${cuantasUbicaciones(n)} ${n === 1 ? "dada" : "dadas"} de alta.`)} />}
      {dialogo?.tipo === "etiquetas" && <EtiquetasUbicaciones almacenId={almacen.id} ubicaciones={marcadas.length > 0 ? marcadas.map((u) => u.id) : null} onCerrar={() => setDialogo(null)} />}
      {dialogo?.tipo === "accion" && dialogo.accion === "Bloquear" && (
        <DialogoMotivo titulo={`Bloquear ${cuantasUbicaciones(marcadas.length)}`} textoAceptar="Bloquear" onCancelar={() => setDialogo(null)} onAceptar={(motivo) => aplicar("Bloquear", motivo)}>
          No entrará nada, y lo que hay ni se servirá ni se reservará. A mano se podrá sacar, traspasar y contar.
        </DialogoMotivo>
      )}
      {dialogo?.tipo === "accion" && dialogo.accion === "Desactivar" && (
        <Confirmacion titulo={`Dar de baja ${cuantasUbicaciones(marcadas.length)}`} textoAceptar="Dar de baja" onAceptar={() => aplicar("Desactivar")} onCancelar={() => setDialogo(null)}>
          Dejan de poder elegirse. Tienen que estar vacías. Se conservan sus movimientos y se pueden reactivar.
        </Confirmacion>
      )}
      {dialogo?.tipo === "accion" && dialogo.accion === "Eliminar" && (
        <Confirmacion titulo={`Eliminar ${cuantasUbicaciones(marcadas.length)}`} textoAceptar="Eliminar" peligro onAceptar={() => aplicar("Eliminar")} onCancelar={() => setDialogo(null)}>
          Solo se pueden eliminar las que no se han usado nunca. Si alguna ya tiene movimientos, no se elimina ninguna: dalas de baja.
        </Confirmacion>
      )}
      {dialogo?.tipo === "error" && <Confirmacion titulo="No se ha podido hacer" onCancelar={() => setDialogo(null)}>{dialogo.mensaje}</Confirmacion>}
    </>
  );
}

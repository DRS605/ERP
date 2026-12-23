import { useCallback, useEffect, useState } from "react";
import { BloquearLotes, DesbloquearLotes } from "../components/BloquearLotes";
import { DarDeBaja } from "../components/DarDeBaja";
import { DataTable, type Columna } from "../components/DataTable";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { Campo, Ficha } from "../components/Ficha";
import { TrazabilidadLote } from "../components/TrazabilidadLote";
import { api } from "../lib/cliente";
import { nombreBloqueo, SITUACIONES, vidaQueQueda, type FichaDeLote, type Lote, type MovimientoLote } from "../lib/fichasLote";
import { cantidad, eur, eurPrecio, fecha, fechaHora } from "../lib/format";
import { nombreMovimiento } from "../lib/movimientosStock";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

interface Props {
  lote: Lote;
  onCerrar: () => void;
  /** Se han corregido sus datos. */
  onGuardado: (mensaje: string) => void;
  /** Ha cambiado aunque la ficha siga abierta: la lista se refresca. */
  onCambio: () => void;
  pestana?: string;
}

const COLUMNAS: Columna<MovimientoLote>[] = [
  { clave: "fecha", titulo: "Fecha", valor: (m) => m.fecha, render: (m) => fecha(m.fecha) },
  { clave: "tipo", titulo: "Movimiento", filtro: "opciones", render: nombreMovimiento },
  { clave: "almacen", titulo: "Almacén", render: (m) => [m.almacen, m.ubicacion].filter(Boolean).join(" · ") },
  { clave: "motivo", titulo: "Motivo", render: (m) => m.motivo },
  { clave: "documento", titulo: "Documento", render: (m) => m.referencia },
  { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (m) => m.cantidad, render: (m) => <span className={m.cantidad < 0 ? "neg" : undefined}>{cantidad(m.cantidad)}</span> },
  { clave: "queda", titulo: "Quedaba", numerica: true, valor: (m) => m.queda, render: (m) => cantidad(m.queda) },
];

const formularioDe = (l: Lote) => ({ caducidad: l.caducidad ?? "", fechaFabricacion: l.fechaFabricacion ?? "", loteProveedor: l.loteProveedor ?? "", observaciones: l.observaciones ?? "" });

/** Ficha de un lote: sus fechas y su procedencia, dónde está, por dónde ha pasado, a quién ha llegado y las veces que se ha bloqueado. */
export function FichaLote({ lote, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const ir = useIr();
  const toast = useToast();
  const [form, setForm] = useState(() => formularioDe(lote));
  const [ficha, setFicha] = useState<FichaDeLote | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<"bloquear" | "desbloquear" | "etiquetas" | "baja" | null>(null);
  const puede = sesion.tienePermiso("inventario.gestionar");
  const actual = ficha?.lote ?? lote;

  const cargar = useCallback(() => {
    api.get<FichaDeLote>(`/inventario/lotes/${lote.id}`).then((f) => { setFicha(f ?? null); setError(""); }).catch((e: Error) => setError(e.message));
  }, [lote.id]);
  useEffect(cargar, [cargar]);

  const escribir = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));
  async function guardar() {
    await api.put(`/inventario/lotes/${lote.id}`, {
      caducidad: form.caducidad || null, fechaFabricacion: form.fechaFabricacion || null, loteProveedor: form.loteProveedor.trim() || null, observaciones: form.observaciones.trim() || null,
    });
    onGuardado("Lote guardado.");
  }
  function hecho(mensaje: string) {
    toast(mensaje, "ok");
    setDialogo(null);
    cargar();
    onCambio();
  }

  const situacion = SITUACIONES[actual.situacion];
  const b = actual.bloqueo;
  const enlace = (texto: string, ruta: string) => (ir ? <button type="button" className="enlace" onClick={() => ir(ruta)}>{texto}</button> : <>{texto}</>);
  const subtitulo = (
    <>
      <span>{enlace(actual.articulo, `/productos/${actual.productoId}?pestana=existencias`)}</span>
      {actual.referencia && <span className="mono">· {actual.referencia}</span>}
      <span>· {cantidadCon(actual.stock, actual.unidad)}</span>
      <span className={`pill ${situacion.clase}`}>{situacion.nombre}</span>
    </>
  );
  const acciones = (
    <>
      {puede && (b
        ? <button type="button" className="btn small terciario" onClick={() => setDialogo("desbloquear")}>Desbloquear</button>
        : <button type="button" className="btn small terciario" onClick={() => setDialogo("bloquear")}>Bloquear</button>)}
      {puede && actual.stock > 0 && <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja lo que queda</button>}
      <button type="button" className="btn small terciario" onClick={() => setDialogo("etiquetas")}>Etiquetas</button>
    </>
  );

  const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <div className="rejilla">
          {b && (
            <p className="aviso error campo ancho-6" role="note">
              {nombreBloqueo(b.tipo)} desde el {fecha(b.desde)}{b.hasta && ` hasta el ${fecha(b.hasta)}`}: {b.motivo}. No se sirve, ni se reserva, ni se usa para fabricar.
            </p>
          )}
          {!b && actual.situacion === "PocaVida" && <p className="aviso campo ancho-6" role="note">{vidaQueQueda(actual.diasParaCaducar)} y para servirlo hacen falta {actual.diasMinimosVida}.</p>}
          <Campo etiqueta="Fabricado el" id="lo_fab"><input id="lo_fab" type="date" value={form.fechaFabricacion} onChange={escribir("fechaFabricacion")} /></Campo>
          <Campo etiqueta="Caducidad" id="lo_cad"><input id="lo_cad" type="date" value={form.caducidad} onChange={escribir("caducidad")} /></Campo>
          <Campo etiqueta="Lote del proveedor" id="lo_prov"><input id="lo_prov" className="mono" maxLength={80} value={form.loteProveedor} onChange={escribir("loteProveedor")} /></Campo>
          <Campo etiqueta="Observaciones" id="lo_obs" ancho={6}><textarea id="lo_obs" rows={3} maxLength={500} value={form.observaciones} onChange={escribir("observaciones")} /></Campo>
          <dl className="datos-lote campo ancho-6">
            <div><dt>Entró el</dt><dd>{fecha(actual.fechaAlta)}</dd></div>
            <div><dt>Procedencia</dt><dd>{actual.origen ?? "Sin indicar"}</dd></div>
            {actual.caducidad && <div><dt>Vida</dt><dd>{vidaQueQueda(actual.diasParaCaducar)}</dd></div>}
            <div><dt>Hay</dt><dd>{cantidadCon(actual.stock, actual.unidad)}{actual.reservado > 0 && `, ${cantidad(actual.reservado)} en reservas`}</dd></div>
            <div><dt>Coste</dt><dd>{eurPrecio(actual.costeUnitario)}</dd></div>
            <div><dt>Valor</dt><dd>{eur(actual.valor)}</dd></div>
          </dl>
        </div>
      ),
    },
    {
      id: "trazabilidad", titulo: "Trazabilidad",
      contenido: <TrazabilidadLote lote={lote} puede={puede} onCambio={hecho} />,
    },
    {
      id: "existencias", titulo: "Existencias",
      contenido: !ficha ? espera : (
        <>
          {ficha.existencias.length === 0 ? <p className="vacio-ficha">Ya no queda nada de este lote.</p> : (
            <table className="tabla-ficha" aria-label="Dónde está">
              <thead><tr><th>Almacén</th><th>Ubicación</th><th className="num">Hay</th><th>No se sirve</th></tr></thead>
              <tbody>
                {ficha.existencias.map((e) => (
                  <tr key={`${e.almacenId}|${e.ubicacionId}`}>
                    <td data-titulo="Almacén">{enlace(e.almacen, `/almacenes/${e.almacenId}?pestana=existencias`)}</td>
                    <td data-titulo="Ubicación" className="mono">{e.ubicacion}</td>
                    <td className={e.cantidad < 0 ? "num neg" : "num"} data-titulo="Hay">{cantidadCon(e.cantidad, actual.unidad)}</td>
                    <td data-titulo="No se sirve">{e.retenido && e.retenido.charAt(0).toUpperCase() + e.retenido.slice(1)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {ficha.reservas.length > 0 && (
            <>
              <h3 className="seccion-ficha">En reservas</h3>
              <table className="tabla-ficha" aria-label="Reservas del lote">
                <thead><tr><th>Desde</th><th>Almacén</th><th>Para</th><th className="num">Cantidad</th></tr></thead>
                <tbody>
                  {ficha.reservas.map((r) => (
                    <tr key={r.id}>
                      <td data-titulo="Desde">{fecha(r.creadoEn)}</td>
                      <td data-titulo="Almacén">{r.almacenNombre}</td>
                      <td data-titulo="Para">{r.referencia ?? (r.origenTipo === "PedidoVenta" ? "Un pedido de venta" : r.origenTipo)}</td>
                      <td className="num" data-titulo="Cantidad">{cantidad(r.cantidad)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
        </>
      ),
    },
    {
      id: "movimientos", titulo: "Movimientos",
      contenido: !ficha ? espera : (
        <DataTable nombres={["movimiento", "movimientos"]} exportarComo={`movimientos-lote-${lote.codigo}`} columnas={COLUMNAS} filas={ficha.movimientos} claveFila={(m) => m.id} vacio="Sin movimientos." />
      ),
    },
    {
      id: "bloqueos", titulo: ficha && ficha.bloqueos.length > 0 ? `Bloqueos (${ficha.bloqueos.length})` : "Bloqueos",
      contenido: !ficha ? espera : ficha.bloqueos.length === 0 ? <p className="vacio-ficha">No se ha bloqueado nunca.</p> : (
        <table className="tabla-ficha" aria-label="Bloqueos del lote">
          <thead><tr><th>Tipo</th><th>Desde</th><th>Hasta</th><th>Motivo</th><th>Cómo acabó</th></tr></thead>
          <tbody>
            {ficha.bloqueos.map((x) => (
              <tr key={x.id}>
                <td data-titulo="Tipo"><span className={`pill ${x.vigente ? SITUACIONES[x.tipo].clase : ""}`}>{nombreBloqueo(x.tipo)}</span></td>
                <td data-titulo="Desde">{fecha(x.desde)}{x.usuario && <span className="dato-menor">{x.usuario}</span>}</td>
                <td data-titulo="Hasta">{x.hasta ? fecha(x.hasta) : x.levantadoEn ? "" : "Sin fecha"}</td>
                <td data-titulo="Motivo">{x.motivo}</td>
                <td data-titulo="Cómo acabó">
                  {x.vigente ? "Sigue bloqueado" : x.levantadoEn ? <>{x.resultado ?? "Se levantó"}<span className="dato-menor">{[x.levantadoPorNombre, fechaHora(x.levantadoEn)].filter(Boolean).join(" · ")}</span></> : "Acabó en su fecha"}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ),
    },
  ];

  return (
    <>
      <Ficha titulo={`Lote ${lote.codigo}`} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones} soloLectura={!puede} inicial={pestana} />
      {dialogo === "bloquear" && <BloquearLotes lotes={[actual]} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo === "desbloquear" && <DesbloquearLotes lotes={[actual]} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo === "baja" && <DarDeBaja lote={actual} onCerrar={() => setDialogo(null)} />}
      {dialogo === "etiquetas" && (
        <EtiquetasArticulos ids={[actual.productoId]} pedidas={[{ productoId: actual.productoId, copias: Math.max(1, actual.stock), lote: actual.codigo, caducidad: actual.caducidad }]} onCerrar={() => setDialogo(null)} />
      )}
    </>
  );
}

import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { SITUACIONES, type Lote, type PasoLote, type TrazabilidadDeLote } from "../lib/fichasLote";
import { cantidad, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { BloquearLotes } from "./BloquearLotes";
import { Enlace } from "./Enlace";
import { EnlaceLote } from "./EnlaceLote";

/** El fijo y el móvil: cada uno se puede marcar. */
const telefonos = (t: string) => t.split(" · ").map((n) => <a key={n} href={`tel:${n.replace(/\s/g, "")}`}>{n}</a>);

const TIPO_DOCUMENTO: Record<string, string> = { Albaran: "Albarán", Factura: "Factura", Ticket: "Ticket" };

interface Props {
  lote: Pick<Lote, "id" | "codigo">;
  puede: boolean;
  /** Se ha bloqueado lo que quedaba. */
  onCambio: (mensaje: string) => void;
}

/** De quién vino un lote, de qué se hizo, en qué se ha usado, a qué clientes ha llegado y qué queda: lo que pide una inspección y con lo que se retira un producto. */
export function TrazabilidadLote({ lote, puede, onCambio }: Props) {
  const ir = useIr();
  const toast = useToast();
  const [t, setT] = useState<TrazabilidadDeLote | null>(null);
  const [error, setError] = useState("");
  const [bloqueando, setBloqueando] = useState(false);
  const ruta = `/inventario/lotes/${lote.id}/trazabilidad`;

  const cargar = useCallback(() => {
    api.get<TrazabilidadDeLote>(ruta).then((d) => { setT(d); setError(""); }).catch((e: Error) => setError(e.message));
  }, [ruta]);
  useEffect(cargar, [cargar]);

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!t) return <p className="vacio-ficha">Cargando…</p>;

  const descargar = (formato: "pdf" | "csv") => descargarListado(`${ruta}.${formato}`, `trazabilidad-${lote.codigo}.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const enlaceLote = (codigo: string | null, id: string | null) =>
    codigo === null ? <span className="muted">Sin lote</span> : <EnlaceLote codigo={codigo} loteId={id === lote.id ? null : id} pestana="trazabilidad" />;
  const porBloquear = t.queda.filter((q) => !q.bloqueo && q.stock > 0);
  const b = t.balance;
  const varios = t.usadoEn.length > 0;

  const pasos = (lista: PasoLote[], nombre: string, titulos: [string, string]) => (
    <table className="tabla-ficha tabla-pasos" aria-label={nombre}>
      <thead><tr><th>Artículo</th><th>Lote</th><th className="num">{titulos[0]}</th><th>Fecha</th><th>{titulos[1]}</th></tr></thead>
      <tbody>
        {lista.map((p, i) => (
          <tr key={i}>
            <td data-titulo="Artículo" style={p.nivel > 1 ? { paddingLeft: 8 + (p.nivel - 1) * 18 } : undefined}>{p.nivel > 1 && <span aria-hidden>↳ </span>}{p.articulo}</td>
            <td data-titulo="Lote">{enlaceLote(p.lote, p.loteId)}{p.loteProveedor && p.loteProveedor !== p.lote && <span className="dato-menor">Lote <span className="mono">{p.loteProveedor}</span></span>}</td>
            <td className="num" data-titulo={titulos[0]}>{cantidadCon(p.cantidad, p.unidad)}</td>
            <td data-titulo="Fecha">{fecha(p.fecha)}</td>
            <td data-titulo={titulos[1]}>{titulos[1] === "Origen" ? p.origen ?? p.documento : p.documento ?? p.motivo}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );

  return (
    <>
      <div className="cabecera-existencias">
        <p className="cifras-existencias" aria-label="Balance del lote">
          <span><strong>{cantidadCon(b.entrado, t.unidad)}</strong> en total</span>
          {b.vendido !== 0 && <span><strong>{cantidad(b.vendido)}</strong> en ventas</span>}
          {b.usado !== 0 && <span><strong>{cantidad(b.usado)}</strong> en fabricación</span>}
          {!!b.devuelto && <span><strong>{cantidad(b.devuelto)}</strong> en devoluciones a proveedores</span>}
          {b.otros !== 0 && <span><strong>{cantidad(b.otros)}</strong> en consumos y ajustes</span>}
          <span><strong>{cantidad(b.queda)}</strong> en el almacén</span>
          {b.sinJustificar !== 0 && <span className="neg"><strong>{cantidad(b.sinJustificar)}</strong> sin justificar</span>}
        </p>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small secondary" onClick={() => void descargar("csv")}>CSV</button>}
          <button type="button" className="btn small secondary" onClick={() => void descargar("pdf")}>PDF</button>
          {puede && porBloquear.length > 0 && <button type="button" className="btn small" onClick={() => setBloqueando(true)}>Bloquear las existencias</button>}
        </div>
      </div>
      {t.cortada && <p className="aviso error" role="note">Trazabilidad incompleta: se ha superado el número máximo de fabricaciones encadenadas.</p>}
      {b.sinJustificar !== 0 && <p className="aviso" role="note">Con existencias cargadas o modificadas sin movimiento, sin trazabilidad.</p>}

      <h3 className="seccion-ficha">Origen</h3>
      {t.proveedor && (
        <p className="nota-campo contacto-lote">
          {t.proveedorId && ir ? <button type="button" className="enlace" onClick={() => ir(`/proveedores/${t.proveedorId}`)}>{t.proveedor}</button> : <strong>{t.proveedor}</strong>}
          {t.proveedorTelefono && telefonos(t.proveedorTelefono)}
          {t.proveedorEmail && <a href={`mailto:${t.proveedorEmail}`}>{t.proveedorEmail}</a>}
          {t.loteProveedor && <span>Lote <span className="mono">{t.loteProveedor}</span></span>}
        </p>
      )}
      {t.entradas.length === 0 ? <p className="vacio-ficha">{t.hechoCon.length > 0 ? "Fabricación propia." : t.origen ?? "Sin entradas registradas."}</p> : (
        <table className="tabla-ficha" aria-label="Entradas del lote">
          <thead><tr><th>Fecha</th><th>Entrada</th><th>Documento</th><th>Albarán</th><th className="num">Cantidad</th></tr></thead>
          <tbody>
            {t.entradas.map((e, i) => (
              <tr key={i}>
                <td data-titulo="Fecha">{fecha(e.fecha)}</td>
                <td data-titulo="Entrada">{e.motivo}</td>
                <td data-titulo="Documento">{e.albaranId ? <Enlace a={`/albaranes-compra/${e.albaranId}`}>{e.documento}</Enlace> : e.documento}</td>
                <td data-titulo="Albarán" className="mono">{e.suAlbaran}</td>
                <td className="num" data-titulo="Cantidad">{cantidadCon(e.cantidad, t.unidad)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {(t.devoluciones?.length ?? 0) > 0 && (
        <>
          <h3 className="seccion-ficha">Devoluciones a proveedores</h3>
          <table className="tabla-ficha" aria-label="Devoluciones a proveedores">
            <thead><tr><th>Fecha</th><th>Devolución</th><th>Proveedor</th><th>Autorización</th><th className="num">Cantidad</th></tr></thead>
            <tbody>
              {t.devoluciones!.map((d, i) => (
                <tr key={i}>
                  <td data-titulo="Fecha">{fecha(d.fecha)}</td>
                  <td data-titulo="Devolución">{d.devolucionId ? <Enlace a={`/devoluciones-compra/${d.devolucionId}`}>{d.documento}</Enlace> : d.documento}</td>
                  <td data-titulo="Proveedor">{d.proveedorId ? <Enlace a={`/proveedores/${d.proveedorId}`}>{d.proveedor}</Enlace> : d.proveedor}</td>
                  <td data-titulo="Autorización" className="mono">{d.autorizacion}</td>
                  <td className="num" data-titulo="Cantidad">{cantidadCon(d.cantidad, t.unidad)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {t.hechoCon.length > 0 && <><h3 className="seccion-ficha">Generado con</h3>{pasos(t.hechoCon, "Generado con", ["Consumido", "Origen"])}</>}
      {varios && <><h3 className="seccion-ficha">Usado en la fabricación de</h3>{pasos(t.usadoEn, "Usado en la fabricación de", ["Fabricado", "Documento"])}</>}

      <h3 className="seccion-ficha">{t.clientes.length === 0 ? "Clientes" : t.clientes.length === 1 ? "Entregado a un cliente" : `Entregado a ${t.clientes.length} clientes`}</h3>
      {t.clientes.length === 0 ? <p className="vacio-ficha">Sin entregas a clientes.</p> : (
        <table className="tabla-ficha" aria-label="Clientes con entregas">
          <thead><tr><th>Cliente</th><th>Contacto</th><th>Entregado</th><th>Documentos</th></tr></thead>
          <tbody>
            {t.clientes.map((c) => (
              <tr key={c.clienteId ?? c.cliente}>
                <td data-titulo="Cliente">{c.clienteId && ir ? <button type="button" className="enlace" onClick={() => ir(`/clientes/${c.clienteId}`)}>{c.cliente}</button> : c.cliente}</td>
                <td data-titulo="Contacto">
                  {c.telefono && <span className="contacto-lote">{telefonos(c.telefono)}</span>}
                  {c.email && <span className="dato-menor"><a href={`mailto:${c.email}`}>{c.email}</a></span>}
                  {!c.telefono && !c.email && <span className="neg">Sin teléfono ni correo</span>}
                </td>
                <td data-titulo="Entregado">{c.lleva.map((l, i) => <div key={i}>{cantidadCon(l.cantidad, l.unidad)}{varios && ` de ${l.articulo}`}{l.lote && l.lote !== t.lote && <> · <span className="mono">{l.lote}</span></>}</div>)}</td>
                <td data-titulo="Documentos">{c.documentos.join(", ")}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {t.ventas.length > 0 && (
        <>
          <h3 className="seccion-ficha">Ventas</h3>
          <table className="tabla-ficha" aria-label="Ventas del lote">
            <thead><tr><th>Fecha</th><th>Documento</th><th>Cliente</th>{varios && <th>Artículo</th>}<th>Enviado a</th><th className="num">Cantidad</th></tr></thead>
            <tbody>
              {t.ventas.map((v, i) => (
                <tr key={i}>
                  <td data-titulo="Fecha">{fecha(v.fecha)}</td>
                  <td data-titulo="Documento">{[v.tipoDocumento && (TIPO_DOCUMENTO[v.tipoDocumento] ?? v.tipoDocumento), v.documento].filter(Boolean).join(" ")}</td>
                  <td data-titulo="Cliente">{v.cliente}</td>
                  {varios && <td data-titulo="Artículo">{v.articulo}{v.lote && <span className="dato-menor mono">{v.lote}</span>}</td>}
                  <td data-titulo="Enviado a">{v.direccionEnvio}</td>
                  <td className={v.cantidad < 0 ? "num neg" : "num"} data-titulo="Cantidad">{cantidadCon(v.cantidad, v.unidad)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {t.queda.length > 0 && (
        <>
          <h3 className="seccion-ficha">Existencias</h3>
          <table className="tabla-ficha" aria-label="Existencias">
            <thead><tr><th>Artículo</th><th>Lote</th><th className="num">Existencias</th><th className="num">En reservas</th><th>Estado</th></tr></thead>
            <tbody>
              {t.queda.map((q) => (
                <tr key={q.loteId}>
                  <td data-titulo="Artículo">{q.articulo}</td>
                  <td data-titulo="Lote">{enlaceLote(q.lote, q.loteId)}</td>
                  <td className="num" data-titulo="Existencias">{cantidadCon(q.stock, q.unidad)}</td>
                  <td className="num" data-titulo="En reservas">{q.reservado > 0 ? cantidad(q.reservado) : ""}</td>
                  <td data-titulo="Estado"><span className={`pill ${q.bloqueo ? SITUACIONES[q.bloqueo].clase : "ok"}`}>{q.bloqueo ? SITUACIONES[q.bloqueo].nombre : "Sin bloquear"}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {bloqueando && (
        <BloquearLotes lotes={porBloquear.map((q) => ({ id: q.loteId, codigo: q.lote, reservado: q.reservado, unidad: q.unidad }))} tipo="Retirada" onCerrar={() => setBloqueando(false)}
          onHecho={(m) => { setBloqueando(false); cargar(); onCambio(m); }} />
      )}
    </>
  );
}

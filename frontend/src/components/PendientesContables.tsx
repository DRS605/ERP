import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { describirCuenta, type CuentaElegible } from "../lib/cuentasContables";
import { eur, fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "./DataTable";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

export interface DocumentoPendiente {
  id: string;
  sentido: string;
  origenTipo: string;
  referencia: string;
  terceroNombre: string;
  fechaDocumento: string;
  fechaRegistro: string;
  total: number;
  ultimoError: string | null;
  /** Cuenta fijada en el documento para toda su base; null = la de sus artículos, su proveedor o las reglas. */
  cuentaResultado: string | null;
}
interface ApuntePropuesto { cuentaCodigo: string; cuentaNombre: string; concepto: string | null; debe: number; haber: number; motivo: string | null; cuentaNueva: boolean }
interface Propuesta { apuntes: ApuntePropuesto[]; totalDebe: number; totalHaber: number; impedimento: string | null }
interface ResultadoLote { contabilizados: number; errores: { id: string; referencia: string; mensaje: string }[] }

const ORIGEN: Record<string, string> = {
  FacturaVenta: "Factura de venta", Ticket: "Ticket", AlbaranVenta: "Albarán de venta", Gasto: "Factura de compra", AlbaranCompra: "Albarán de compra", Consumo: "Consumo interno",
};
const mensajeDe = (e: unknown, sino: string) => (e instanceof Error ? e.message : sino);

/** Documentos pendientes de contabilizar: se revisa el asiento de cada uno (fecha de registro y cuenta) y se contabilizan por lotes. */
export function PendientesContables({ onContabilizado }: { onContabilizado: () => void }) {
  const toast = useToast();
  const puede = sesion.tienePermiso("contabilidad.gestionar");
  const [pendientes, setPendientes] = useState<DocumentoPendiente[] | null>(null);
  const [error, setError] = useState("");
  const [marcados, setMarcados] = useState<Set<string>>(new Set());
  const [abierto, setAbierto] = useState<DocumentoPendiente | null>(null);
  const [ocupado, setOcupado] = useState(false);

  const cargar = useCallback(() => {
    setMarcados(new Set());
    api.get<DocumentoPendiente[]>("/contabilidad/pendientes")
      .then((l) => { setPendientes(l ?? []); setError(""); })
      .catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const alternar = (id: string) =>
    setMarcados((m) => {
      const n = new Set(m);
      if (!n.delete(id)) n.add(id);
      return n;
    });
  const todos = !!pendientes?.length && marcados.size === pendientes.length;

  async function contabilizar(ids: string[]): Promise<ResultadoLote> {
    const r = await api.post<ResultadoLote>("/contabilidad/pendientes/contabilizar", { ids });
    if (r.contabilizados > 0) onContabilizado();
    return r;
  }
  async function contabilizarMarcados() {
    setOcupado(true);
    try {
      const r = await contabilizar([...marcados]);
      const hechos = r.contabilizados === 1 ? "1 documento contabilizado." : `${r.contabilizados} documentos contabilizados.`;
      if (r.errores.length > 0) toast(`${hechos} Sin contabilizar: ${r.errores.map((e) => `${e.referencia} (${e.mensaje})`).join("; ")}`, "err");
      else toast(hechos, "ok");
    } catch (e) {
      toast(mensajeDe(e, "No se han podido contabilizar."), "err");
    } finally {
      setOcupado(false);
      cargar();
    }
  }

  const columnas: Columna<DocumentoPendiente>[] = [
    ...(puede ? [{
      clave: "marca", titulo: "",
      render: (p: DocumentoPendiente) => (
        <input type="checkbox" aria-label={`Seleccionar ${p.referencia}`} checked={marcados.has(p.id)} onChange={() => alternar(p.id)} onClick={(e) => e.stopPropagation()} />
      ),
    }] : []),
    { clave: "referencia", titulo: "Documento", render: (p) => <strong>{p.referencia}</strong> },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", render: (p) => ORIGEN[p.origenTipo] ?? p.origenTipo },
    { clave: "tercero", titulo: "Cliente, proveedor o artículo", render: (p) => p.terceroNombre },
    { clave: "fecha", titulo: "Fecha", render: (p) => fecha(p.fechaDocumento) },
    { clave: "registro", titulo: "Registro", render: (p) => fecha(p.fechaRegistro) },
    { clave: "cuenta", titulo: "Cuenta fijada", render: (p) => p.cuentaResultado && <span className="mono">{p.cuentaResultado}</span> },
    { clave: "aviso", titulo: "Aviso", render: (p) => p.ultimoError && <span style={{ color: "var(--neg)" }}>{p.ultimoError}</span> },
    { clave: "total", titulo: "Total", numerica: true, valor: (p) => p.total, render: (p) => <strong>{eur(p.total)}</strong>, suma: (t) => eur(t) },
  ];

  if (error) return <p style={{ color: "var(--neg)" }}>{error}</p>;
  if (pendientes === null) return <p className="muted">Cargando…</p>;
  return (
    <>
      {puede && pendientes.length > 0 && (
        <div style={{ display: "flex", gap: 8, marginBottom: 12 }}>
          <button className="btn small" disabled={marcados.size === 0 || ocupado} onClick={contabilizarMarcados}>
            {ocupado ? "Contabilizando…" : `Contabilizar${marcados.size > 0 ? ` ${marcados.size}` : ""}`}
          </button>
          <button className="btn small secondary" onClick={() => setMarcados(todos ? new Set() : new Set(pendientes.map((p) => p.id)))}>{todos ? "Quitar la selección" : "Seleccionar todos"}</button>
        </div>
      )}
      <div className="tarjeta-lista">
        <DataTable nombres={["documento", "documentos"]} exportarComo="pendientes-de-contabilizar" columnas={columnas} filas={pendientes} claveFila={(p) => p.id} onFila={setAbierto} vacio="Nada pendiente de contabilizar." />
      </div>
      {abierto && (
        <AsientoPendiente documento={abierto} puede={puede}
          onCambio={(d) => { setAbierto(d); setPendientes((l) => l?.map((p) => (p.id === d.id ? d : p)) ?? l); }}
          onContabilizar={async () => {
            const r = await contabilizar([abierto.id]);
            if (r.errores.length > 0) throw new Error(r.errores[0].mensaje);
            setAbierto(null);
            toast(`${abierto.referencia} contabilizado.`, "ok");
            cargar();
          }}
          onCerrar={() => setAbierto(null)} />
      )}
    </>
  );
}

interface PropsAsiento {
  documento: DocumentoPendiente;
  puede: boolean;
  onCambio: (d: DocumentoPendiente) => void;
  onContabilizar: () => Promise<void>;
  onCerrar: () => void;
}

/** El asiento que saldría de un documento, con el porqué de cada cuenta; al cambiar su fecha o su cuenta se vuelve a calcular. */
function AsientoPendiente({ documento, puede, onCambio, onContabilizar, onCerrar }: PropsAsiento) {
  const { id, sentido, fechaRegistro, cuentaResultado } = documento;
  const [propuesta, setPropuesta] = useState<Propuesta | null>(null);
  const [error, setError] = useState("");
  const [plan, setPlan] = useState<CuentaElegible[]>([]);
  const [cuenta, setCuenta] = useState(cuentaResultado ?? "");
  const [registro, setRegistro] = useState(fechaRegistro);
  const [ocupado, setOcupado] = useState(false);
  const venta = sentido === "Venta";
  const consumo = sentido === "Interno";
  // Lo que puede ser la cuenta del documento: ingresos en las ventas; gasto, inmovilizado o existencias en las compras.
  const grupos = venta ? "7" : consumo ? "6" : "632";

  useEffect(() => {
    api.get<CuentaElegible[]>("/contabilidad/cuentas-articulo").then((l) => setPlan(Array.isArray(l) ? l : [])).catch(() => setPlan([]));
  }, []);
  useEffect(() => {
    let vigente = true;
    api.get<Propuesta>(`/contabilidad/pendientes/${id}/propuesta`)
      .then((p) => vigente && setPropuesta(p))
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id, fechaRegistro, cuentaResultado]);

  async function cambiar(ruta: string, cuerpo: unknown, cambio: Partial<DocumentoPendiente>, deshacer: () => void) {
    setOcupado(true);
    setError("");
    try {
      await api.put(`/contabilidad/pendientes/${id}/${ruta}`, cuerpo);
      onCambio({ ...documento, ...cambio });
    } catch (e) {
      deshacer();
      setError(mensajeDe(e, "No se ha podido cambiar."));
    } finally {
      setOcupado(false);
    }
  }
  function cambiarCuenta() {
    const nueva = cuenta.trim();
    if (nueva === (cuentaResultado ?? "")) return;
    void cambiar("cuenta", { cuenta: nueva || null }, { cuentaResultado: nueva || null }, () => setCuenta(cuentaResultado ?? ""));
  }
  function cambiarRegistro() {
    if (registro === fechaRegistro) return;
    if (!registro) { setRegistro(fechaRegistro); return; }
    void cambiar("fecha-registro", { fecha: registro }, { fechaRegistro: registro }, () => setRegistro(fechaRegistro));
  }

  const elegida = cuenta.trim() ? describirCuenta(cuenta.trim(), plan) : null;
  const sePuede = puede && !!propuesta && !propuesta.impedimento && !ocupado;
  return (
    <Modal titulo={`${documento.referencia} · ${documento.terceroNombre}`} ancho={920} textoGuardar="Contabilizar" onGuardar={sePuede ? onContabilizar : undefined} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Fecha de registro" id="pd_registro">
          <input id="pd_registro" type="date" value={registro} disabled={!puede} onChange={(e) => setRegistro(e.target.value)} onBlur={cambiarRegistro} />
        </Campo>
        <Campo etiqueta={venta ? "Cuenta de ingreso para todo el documento" : consumo ? "Cuenta de consumo" : "Cuenta de gasto para todo el documento"} id="pd_cuenta" ancho={4}>
          <input id="pd_cuenta" className="mono" inputMode="numeric" maxLength={12} list="pd_cuentas" value={cuenta} disabled={!puede} onChange={(e) => setCuenta(e.target.value)}
            onBlur={cambiarCuenta} onKeyDown={(e) => e.key === "Enter" && cambiarCuenta()} />
          <datalist id="pd_cuentas">
            {plan.filter((c) => grupos.includes(c.codigo[0])).map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}
          </datalist>
        </Campo>
      </div>
      <p className="nota-campo">{elegida ? elegida.nombre + (elegida.nueva ? ", se da de alta al contabilizar" : "") : cuenta.trim() ? "" : consumo ? "La del artículo o la de su familia." : "Cada línea va a la cuenta de su artículo."}</p>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta?.impedimento && <p className="aviso error" role="alert">No se puede contabilizar: {propuesta.impedimento}</p>}
      {propuesta ? (
        <table className="tabla-ficha" aria-label="Asiento propuesto">
          <thead>
            <tr><th>Cuenta</th><th>Nombre</th><th>De dónde sale</th><th className="num">Debe</th><th className="num">Haber</th></tr>
          </thead>
          <tbody>
            {propuesta.apuntes.map((a, i) => (
              <tr key={i}>
                <td className="mono">{a.cuentaCodigo}</td>
                <td>{a.cuentaNombre}{a.cuentaNueva && ", se da de alta"}</td>
                <td>{a.motivo}</td>
                <td className="num">{a.debe ? eur(a.debe) : ""}</td>
                <td className="num">{a.haber ? eur(a.haber) : ""}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr><td colSpan={3}>Totales</td><td className="num">{eur(propuesta.totalDebe)}</td><td className="num">{eur(propuesta.totalHaber)}</td></tr>
          </tfoot>
        </table>
      ) : !error && <p className="vacio-ficha">Cargando…</p>}
    </Modal>
  );
}

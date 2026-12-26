import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { eur, fecha as dia } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { redondear } from "../lib/redondeo";
import {
  ivaIncluido, porDevolver, RUTA_REMESAS, type DevolucionesLeidas, type DevolucionLeida, type LineaRemesa, type MotivoDevolucion, type PorDevolver, type PropuestaLiquidacion, type Remesa,
} from "../lib/remesas";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { TotalDocumento } from "./TotalDocumento";

/** Un importe escrito, o cero. */
const num = (s: string) => Number(s) || 0;
const deImporte = (n: number) => (n > 0 ? String(n) : "");

/** Los motivos de devolución de los adeudos, con su código. */
export function useMotivosDevolucion(): MotivoDevolucion[] {
  const [motivos, setMotivos] = useState<MotivoDevolucion[]>([]);
  useEffect(() => { api.get<MotivoDevolucion[]>(`${RUTA_REMESAS}/motivos-devolucion`).then((m) => setMotivos(Array.isArray(m) ? m : [])).catch(() => undefined); }, []);
  return motivos;
}

/** Lo que cobra la entidad: con IVA es una factura suya, que se registra con su número. */
export function FacturaDeLaEntidad({ id, iva, factura, conFicha, onIva, onFactura }: { id: string; iva: string; factura: string; conFicha: boolean; onIva: (v: string) => void; onFactura: (v: string) => void }) {
  return (
    <>
      <Campo etiqueta="IVA (€)" id={`${id}_iva`} ancho={2}><input id={`${id}_iva`} type="number" min="0" step="0.01" value={iva} onChange={(e) => onIva(e.target.value)} /></Campo>
      {num(iva) > 0 && <Campo etiqueta="Nº de factura de la entidad" id={`${id}_factura`} ancho={2} obligatorio><input id={`${id}_factura`} maxLength={60} value={factura} onChange={(e) => onFactura(e.target.value)} /></Campo>}
      {num(iva) > 0 && !conFicha && <p className="aviso campo-entero" role="note"><span>Para registrar la factura, asigna a la cuenta bancaria su entidad como acreedor.</span></p>}
    </>
  );
}

/** El anticipo de una remesa al descuento, o el cobro de sus adeudos. */
export function LiquidarRemesa({ remesa: r, tipo, onCerrar, onHecho }: { remesa: Remesa; tipo: "Anticipo" | "Cobro"; onCerrar: () => void; onHecho: (r: Remesa) => void }) {
  const anticipo = tipo === "Anticipo";
  const cargos = [...new Set((r.lineas ?? []).filter((l) => l.estado === "Incluida" && !l.movimientoId).map((l) => l.fechaCargo))].sort();
  const hoy = hoyIso();
  // Los que ya se han cargado o, si aún no hay ninguno, los del primer día.
  const [fecha, setFecha] = useState(anticipo || !cargos[0] || cargos[0] <= hoy ? hoy : cargos[0]);
  const [abono, setAbono] = useState<"cargo" | "unico">("cargo");
  const [diaAbono, setDiaAbono] = useState(hoy);
  const [propuesta, setPropuesta] = useState<PropuestaLiquidacion | null>(null);
  const [intereses, setIntereses] = useState("");
  const [comisiones, setComisiones] = useState("");
  const [iva, setIva] = useState("");
  const [factura, setFactura] = useState("");
  const [error, setError] = useState("");
  useEffect(() => {
    if (!fecha) return undefined;
    let vigente = true;
    api.get<PropuestaLiquidacion>(`${RUTA_REMESAS}/${r.id}/propuesta?tipo=${tipo}&fecha=${fecha}`).then((p) => {
      if (!vigente) return;
      setPropuesta(p); setError("");
      setIntereses(deImporte(p.intereses)); setComisiones(deImporte(p.comisiones)); setIva(deImporte(p.iva));
    }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [r.id, tipo, fecha]);

  const nominal = propuesta?.nominal ?? 0;
  const liquido = redondear((anticipo || !r.fechaAnticipo ? nominal : 0) - num(intereses) - num(comisiones) - num(iva));
  async function registrar() {
    if (!fecha || (!anticipo && abono === "unico" && !diaAbono)) throw new Error("Indica la fecha.");
    if (num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    onHecho(anticipo
      ? await api.post<Remesa>(`${RUTA_REMESAS}/${r.id}/anticipar`, { fecha, intereses: num(intereses), comisiones: num(comisiones) })
      : await api.post<Remesa>(`${RUTA_REMESAS}/${r.id}/cobrar`, {
        fecha: abono === "unico" ? diaAbono : null, hasta: fecha, gastos: num(comisiones) > 0 || num(iva) > 0 ? { comisiones: num(comisiones), iva: num(iva), numeroFactura: factura.trim() || null } : null,
      }));
  }
  return (
    <Modal titulo={`${anticipo ? "Anticipo" : "Cobro"} de la remesa ${r.numero}`} ancho={660} textoGuardar={anticipo ? "Registrar anticipo" : "Registrar cobro"} onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta={anticipo ? "Fecha" : "Adeudos con cargo hasta"} id="lr_fecha" ancho={2}><input id="lr_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {!anticipo && (
          <Campo etiqueta="Fecha de abono" id="lr_abono" ancho={2}>
            <select id="lr_abono" value={abono} onChange={(e) => setAbono(e.target.value as typeof abono)}><option value="cargo">Según fecha de cargo</option><option value="unico">Fecha única</option></select>
          </Campo>
        )}
        {!anticipo && abono === "unico" && <Campo etiqueta="Día del abono" id="lr_dia" ancho={2}><input id="lr_dia" type="date" value={diaAbono} onChange={(e) => setDiaAbono(e.target.value)} /></Campo>}
        {anticipo && <Campo etiqueta="Intereses (€)" id="lr_intereses" ancho={2}><input id="lr_intereses" type="number" min="0" step="0.01" value={intereses} onChange={(e) => setIntereses(e.target.value)} /></Campo>}
        <Campo etiqueta="Comisiones (€)" id="lr_comisiones" ancho={2}><input id="lr_comisiones" type="number" min="0" step="0.01" value={comisiones} onChange={(e) => setComisiones(e.target.value)} /></Campo>
        {!anticipo && <FacturaDeLaEntidad id="lr" iva={iva} factura={factura} conFicha={r.entidadConFicha} onIva={setIva} onFactura={setFactura} />}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta?.aviso && <p className="aviso" role="note"><span>{propuesta.aviso}</span></p>}
      {!anticipo && fecha > hoy && abono === "cargo" && cargos.some((c) => c > hoy && c <= fecha) && <p className="aviso" role="note"><span>Incluye adeudos con cargo posterior a hoy, que se cobran con esa fecha.</span></p>}
      <div className="totales-documento">
        <TotalDocumento etiqueta={propuesta?.adeudos === 1 ? "1 adeudo" : `${propuesta?.adeudos ?? 0} adeudos`} valor={eur(nominal)} />
        {!anticipo && r.fechaAnticipo && <TotalDocumento etiqueta="Cancelación del anticipo" valor={eur(-nominal)} />}
        {num(intereses) > 0 && <TotalDocumento etiqueta="Intereses" valor={eur(-num(intereses))} />}
        {num(comisiones) > 0 && <TotalDocumento etiqueta="Comisiones" valor={eur(-num(comisiones))} />}
        {num(iva) > 0 && <TotalDocumento etiqueta="IVA de las comisiones" valor={eur(-num(iva))} />}
        <TotalDocumento etiqueta="Abono en cuenta" valor={eur(liquido)} fuerte />
      </div>
    </Modal>
  );
}

/** Los adeudos que se devuelven, con el motivo y los gastos de cada uno. */
function TablaDevoluciones({ adeudos, motivos, onCambio }: { adeudos: PorDevolver[]; motivos: MotivoDevolucion[]; onCambio: (lineaId: string, cambio: Partial<PorDevolver>) => void }) {
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Adeudos devueltos">
        <thead><tr><th>Documento</th><th>Cliente</th><th className="num">Importe</th><th>Motivo</th><th className="num">Gastos (€)</th></tr></thead>
        <tbody>
          {adeudos.map((a) => (
            <tr key={a.lineaId}>
              <td data-titulo="Documento"><span className="mono entero">{a.documento}</span></td><td data-titulo="Cliente">{a.cliente}</td><td data-titulo="Importe" className="num">{eur(a.importe)}</td>
              <td data-titulo="Motivo">
                <div>
                  <select aria-label={`Motivo de ${a.documento}`} value={a.codigo} onChange={(e) => onCambio(a.lineaId, { codigo: e.target.value, motivo: "" })}>
                    <option value="">Otro motivo</option>
                    {motivos.map((m) => <option key={m.codigo} value={m.codigo}>{m.codigo} · {m.nombre}</option>)}
                    {a.codigo && !motivos.some((m) => m.codigo === a.codigo) && <option value={a.codigo}>{a.codigo}</option>}
                  </select>
                  {!a.codigo && <input aria-label={`Otro motivo de ${a.documento}`} maxLength={200} value={a.motivo} onChange={(e) => onCambio(a.lineaId, { motivo: e.target.value })} />}
                  {motivos.find((m) => m.codigo === a.codigo)?.revisarMandato && <span className="dato-menor">Requiere revisar la cuenta o el mandato</span>}
                </div>
              </td>
              <td data-titulo="Gastos" className="num"><input className="num" aria-label={`Gastos de ${a.documento}`} type="number" min="0" step="0.01" value={a.gastos} onChange={(e) => onCambio(a.lineaId, { gastos: e.target.value })} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Lo común de registrar devoluciones: la fecha, los gastos de la entidad y si se repercuten al cliente. */
function useDevoluciones(iniciales: PorDevolver[], { fecha: suya, porcentajeIva, conFicha }: { fecha: string; porcentajeIva: number | null; conFicha: boolean }) {
  const motivos = useMotivosDevolucion();
  const [adeudos, setAdeudos] = useState(iniciales);
  const [fecha, setFecha] = useState(suya);
  const [suIva, setSuIva] = useState<string | null>(null);
  const [factura, setFactura] = useState("");
  const [repercutir, setRepercutir] = useState(false);
  const gastos = redondear(adeudos.reduce((t, a) => t + num(a.gastos), 0));
  const iva = suIva ?? deImporte(ivaIncluido(gastos, porcentajeIva));
  const cargo = redondear(adeudos.reduce((t, a) => t + a.importe, 0) + gastos);
  async function registrar(): Promise<number> {
    if (adeudos.length === 0) throw new Error("Selecciona al menos un adeudo.");
    if (!fecha) throw new Error("Indica la fecha.");
    if (gastos > 0 && num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    await api.post(`${RUTA_REMESAS}/devoluciones`, {
      adeudos: adeudos.map((a) => ({ lineaId: a.lineaId, codigo: a.codigo || null, motivo: a.motivo.trim() || null, gastos: num(a.gastos) })), fecha, iva: gastos > 0 ? num(iva) : 0, numeroFactura: factura.trim() || null,
      repercutir: repercutir && gastos > 0,
    });
    return adeudos.length;
  }
  const campos = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Fecha de la devolución" id="dv_fecha" ancho={2}><input id="dv_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {gastos > 0 && <FacturaDeLaEntidad id="dv" iva={iva} factura={factura} conFicha={conFicha} onIva={setSuIva} onFactura={setFactura} />}
      </div>
      {adeudos.length > 0 && <TablaDevoluciones adeudos={adeudos} motivos={motivos} onCambio={(id, cambio) => setAdeudos((l) => l.map((a) => (a.lineaId === id ? { ...a, ...cambio } : a)))} />}
      {gastos > 0 && <label className="casilla"><input type="checkbox" checked={repercutir} onChange={(e) => setRepercutir(e.target.checked)} /> Reclamar los gastos al cliente</label>}
      <div className="totales-documento">
        <TotalDocumento etiqueta={adeudos.length === 1 ? "1 adeudo" : `${adeudos.length} adeudos`} valor={eur(redondear(cargo - gastos))} />
        {gastos > 0 && <TotalDocumento etiqueta="Gastos de devolución" valor={eur(gastos)} />}
        <TotalDocumento etiqueta="Cargo en cuenta" valor={eur(cargo)} fuerte />
      </div>
    </>
  );
  return { campos, registrar, poner: setAdeudos, ponerFecha: setFecha };
}

/** Registra la devolución de uno o varios adeudos de una remesa. */
export function DevolverAdeudos({ remesa: r, lineas, onCerrar, onHecho }: { remesa: Remesa; lineas: LineaRemesa[]; onCerrar: () => void; onHecho: () => void }) {
  const { campos, registrar } = useDevoluciones(lineas.map(porDevolver), { fecha: hoyIso(), porcentajeIva: r.ivaComisiones, conFicha: r.entidadConFicha });
  return (
    <Modal titulo={`Devolución de adeudos de la remesa ${r.numero}`} ancho={900} textoGuardar="Registrar devolución" onGuardar={async () => { await registrar(); onHecho(); }} onCerrar={onCerrar}>
      {campos}
    </Modal>
  );
}

const suyas = (l: DevolucionLeida[]): PorDevolver[] => l.filter((d) => !d.problema && d.lineaId).map((d) => ({
  lineaId: d.lineaId!, documento: d.documento, cliente: d.cliente, importe: d.importe ?? 0, codigo: d.codigo ?? "", motivo: d.codigo ? "" : d.motivo ?? "", gastos: deImporte(d.gastosPropuestos),
}));

/** Lee el fichero de devoluciones del banco (pain.002) y registra las que corresponden a adeudos de la empresa. */
export function DevolucionesDelBanco({ onCerrar, onHecho }: { onCerrar: () => void; onHecho: (cuantas: number) => void }) {
  const [leidas, setLeidas] = useState<DevolucionesLeidas | null>(null);
  const [error, setError] = useState("");
  const [nombre, setNombre] = useState("");
  const entrada = useRef<HTMLInputElement>(null);
  async function leer(fichero: File | undefined) {
    if (!fichero) return;
    setNombre(fichero.name); setError(""); setLeidas(null);
    try {
      setLeidas(await api.post<DevolucionesLeidas>(`${RUTA_REMESAS}/devoluciones/leer`, { contenido: await fichero.text() }));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo leer el fichero.");
    }
  }
  const elegir = (
    <p className="botones-lineas">
      <button type="button" className={`btn small ${leidas ? "secondary" : ""}`} onClick={() => entrada.current?.click()}>{nombre ? "Cambiar de fichero" : "Seleccionar fichero"}</button>
      <input ref={entrada} type="file" accept=".xml,text/xml,application/xml" hidden aria-label="Fichero de devoluciones" onChange={(e) => { void leer(e.target.files?.[0]); e.target.value = ""; }} />
      {nombre && <span className="mono">{nombre}</span>}
    </p>
  );
  if (!leidas) {
    return (
      <Modal titulo="Importar devoluciones del banco" ancho={620} onCerrar={onCerrar}>
        <p>Fichero SEPA de estado de los adeudos (pain.002).</p>
        {elegir}
        {error && <p className="aviso error" role="alert">{error}</p>}
      </Modal>
    );
  }
  return <DevolucionesDelFichero key={nombre} leidas={leidas} elegir={elegir} onCerrar={onCerrar} onHecho={onHecho} />;
}

function DevolucionesDelFichero({ leidas, elegir, onCerrar, onHecho }: { leidas: DevolucionesLeidas; elegir: React.ReactNode; onCerrar: () => void; onHecho: (cuantas: number) => void }) {
  const validas = suyas(leidas.devoluciones);
  const problemas = leidas.devoluciones.filter((d) => d.problema);
  const { campos, registrar } = useDevoluciones(validas, { fecha: leidas.fecha ?? hoyIso(), porcentajeIva: leidas.ivaComisiones, conFicha: leidas.entidadConFicha });
  return (
    <Modal titulo="Importar devoluciones del banco" ancho={900} textoGuardar={validas.length === 1 ? "Registrar 1 devolución" : `Registrar ${validas.length} devoluciones`} onCerrar={onCerrar}
      onGuardar={validas.length === 0 ? undefined : async () => { onHecho(await registrar()); }}>
      {elegir}
      {leidas.fecha && <p>Fichero del {dia(leidas.fecha)}.</p>}
      {leidas.devoluciones.length === 0 && <p className="vacio-ficha">El fichero no contiene devoluciones.</p>}
      {validas.length > 0 && campos}
      {problemas.length > 0 && (
        <>
          <h3 className="seccion-ficha">No registrables</h3>
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Devoluciones no registrables">
              <thead><tr><th>Adeudo</th><th>Cliente</th><th>Remesa</th><th className="num">Importe</th><th>Incidencia</th></tr></thead>
              <tbody>
                {problemas.map((d, i) => (
                  <tr key={i}>
                    <td data-titulo="Adeudo" className="mono">{d.documento}</td><td data-titulo="Cliente">{d.cliente}</td><td data-titulo="Remesa">{d.remesaNumero}</td><td data-titulo="Importe" className="num">{d.importe === null ? "" : eur(d.importe)}</td>
                    <td data-titulo="Incidencia">{d.problema}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </Modal>
  );
}

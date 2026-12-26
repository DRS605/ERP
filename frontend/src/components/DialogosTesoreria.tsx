import { useMemo, useState } from "react";
import { cajasAbiertas, useCajas } from "../lib/cajas";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { cargosNetos, cuerpoConceptos, RUTA_OPERACIONES, type ConceptoNuevo, type Operacion } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import { useCuentasPropias } from "./CobroDeFactura";
import { conceptoVacio, ConceptosOperacion, useConceptosOfrecidos } from "./ConceptosOperacion";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { TotalDocumento } from "./TotalDocumento";

interface Props {
  /** La cuenta desde la que se abre. */
  cuentaId?: string;
  onCerrar: () => void;
  onHecho: (o: Operacion) => void;
}

const comprobar = (conceptos: ConceptoNuevo[]) => {
  if (conceptos.some((c) => !c.concepto || !(Number(c.importe) > 0))) throw new Error("Indica el concepto y el importe de cada línea.");
};

/** Un traspaso entre dos cuentas de la empresa, o entre una cuenta y una caja. */
export function NuevoTraspaso({ cuentaId, onCerrar, onHecho }: Props) {
  const cuentas = useCuentasPropias(true);
  const { cajas } = useCajas();
  const abiertas = useMemo(() => cajasAbiertas(cajas ?? []), [cajas]);
  const [f, setF] = useState({ desde: cuentaId ? `cuenta:${cuentaId}` : "", hasta: "", importe: "", fecha: hoyIso(), referencia: "", notas: "" });
  const [conceptos, setConceptos] = useState<ConceptoNuevo[]>([]);
  const ofrecidos = useConceptosOfrecidos();
  const campo = (que: keyof typeof f) => (e: { target: { value: string } }) => setF((x) => ({ ...x, [que]: e.target.value }));
  const lugares = (id: "desde" | "hasta", otro: string) => (
    <select id={`tr_${id}`} value={f[id]} onChange={campo(id)}>
      <option value="">Seleccionar</option>
      {cuentas.map((c) => ({ valor: `cuenta:${c.id}`, nombre: c.alias })).concat(abiertas.map((c) => ({ valor: `caja:${c.id}`, nombre: c.nombre }))).filter((l) => l.valor !== otro).map((l) => <option key={l.valor} value={l.valor}>{l.nombre}</option>)}
    </select>
  );
  async function registrar() {
    if (!f.desde || !f.hasta) throw new Error("Indica la cuenta de origen y la de destino.");
    if (!(Number(f.importe) > 0)) throw new Error("Indica el importe.");
    comprobar(conceptos);
    const [[deQue, de], [aQue, a]] = [f.desde.split(":"), f.hasta.split(":")];
    onHecho(await api.post<Operacion>(RUTA_OPERACIONES, {
      tipo: "Traspaso", fecha: f.fecha || null, cuentaBancariaId: deQue === "cuenta" ? de : null, cajaId: deQue === "caja" ? de : null, destinoCuentaId: aQue === "cuenta" ? a : null, destinoCajaId: aQue === "caja" ? a : null,
      importe: Number(f.importe), referencia: f.referencia.trim() || null, notas: f.notas.trim() || null, conceptos: cuerpoConceptos(conceptos),
    }));
  }
  const gastos = cargosNetos(conceptos);
  return (
    <Modal titulo="Nuevo traspaso" ancho={conceptos.length > 0 ? 860 : 620} textoGuardar="Registrar traspaso" onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Origen" id="tr_desde" ancho={3}>{lugares("desde", f.hasta)}</Campo>
        <Campo etiqueta="Destino" id="tr_hasta" ancho={3}>{lugares("hasta", f.desde)}</Campo>
        <Campo etiqueta="Importe (€)" id="tr_importe" ancho={3}><input id="tr_importe" type="number" min="0" step="0.01" value={f.importe} onChange={campo("importe")} /></Campo>
        <Campo etiqueta="Fecha" id="tr_fecha" ancho={3}><input id="tr_fecha" type="date" value={f.fecha} onChange={campo("fecha")} /></Campo>
        <Campo etiqueta="Referencia" id="tr_ref" ancho={6}><input id="tr_ref" maxLength={100} value={f.referencia} onChange={campo("referencia")} /></Campo>
      </div>
      <h3 className="seccion-ficha">Gastos del traspaso</h3>
      <ConceptosOperacion titulo="Gastos del traspaso" conceptos={conceptos} ofrecidos={ofrecidos} onCambio={setConceptos} />
      {gastos !== 0 && <div className="totales-documento"><TotalDocumento etiqueta="Cargo en la cuenta de origen" valor={eur(redondear((Number(f.importe) || 0) + gastos))} fuerte /></div>}
    </Modal>
  );
}

/** Dinero que entra o sale de una cuenta bancaria sin documento: comisiones, intereses, nóminas, impuestos… */
export function NuevoMovimiento({ cuentaId, onCerrar, onHecho }: Props) {
  const cuentas = useCuentasPropias(true);
  const [f, setF] = useState({ cuenta: cuentaId ?? "", fecha: hoyIso(), referencia: "", notas: "" });
  const [conceptos, setConceptos] = useState<ConceptoNuevo[]>([conceptoVacio()]);
  const ofrecidos = useConceptosOfrecidos();
  const campo = (que: keyof typeof f) => (e: { target: { value: string } }) => setF((x) => ({ ...x, [que]: e.target.value }));
  const cuenta = f.cuenta || cuentas.find((c) => c.predeterminada)?.id || cuentas[0]?.id || "";
  const total = -cargosNetos(conceptos);
  async function registrar() {
    if (!cuenta) throw new Error("Indica la cuenta bancaria.");
    comprobar(conceptos);
    onHecho(await api.post<Operacion>(RUTA_OPERACIONES, {
      tipo: "Apunte", fecha: f.fecha || null, cuentaBancariaId: cuenta, referencia: f.referencia.trim() || null, notas: f.notas.trim() || null, conceptos: cuerpoConceptos(conceptos),
    }));
  }
  return (
    <Modal titulo="Nuevo movimiento directo" ancho={860} textoGuardar="Registrar movimiento" onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Cuenta bancaria" id="mv_cuenta"><select id="mv_cuenta" value={cuenta} onChange={campo("cuenta")}>{cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}</select></Campo>
        <Campo etiqueta="Fecha" id="mv_fecha"><input id="mv_fecha" type="date" value={f.fecha} onChange={campo("fecha")} /></Campo>
        <Campo etiqueta="Referencia" id="mv_ref"><input id="mv_ref" maxLength={100} value={f.referencia} onChange={campo("referencia")} /></Campo>
      </div>
      <h3 className="seccion-ficha">Conceptos</h3>
      <ConceptosOperacion titulo="Conceptos" conceptos={conceptos} ofrecidos={ofrecidos} onCambio={setConceptos} minimo={1} />
      <div className="totales-documento"><TotalDocumento etiqueta={total < 0 ? "Cargo en la cuenta" : "Abono en la cuenta"} valor={eur(Math.abs(total))} fuerte /></div>
    </Modal>
  );
}

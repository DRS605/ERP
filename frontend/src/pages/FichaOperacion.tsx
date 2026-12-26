import { useCallback, useEffect, useState } from "react";
import { AsientoDocumento } from "../components/AsientoDocumento";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, Ficha } from "../components/Ficha";
import { METODOS_COBRO } from "../components/RegistrarCobro";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import { eur, fecha, fechaHora } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { dineroEn } from "../lib/moneda";
import { gestiona, nombreMedio, nombreOrigen, nombreTipo, RUTA_OPERACIONES, rutaDeDocumento, type Operacion } from "../lib/operaciones";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Se ha corregido o anulado. */
  onCambio: () => void;
}

/** Un cobro, un pago, un traspaso o un movimiento directo ya registrado: lo que salda, por dónde ha pasado el dinero y su asiento. */
export function FichaOperacion({ id, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const [o, setO] = useState<Operacion | null>(null);
  const [error, setError] = useState("");
  const [anulando, setAnulando] = useState(false);
  const [form, setForm] = useState({ cuenta: "", medio: "", referencia: "", notas: "" });
  const cuentas = useCuentasPropias(true);
  const poner = useCallback((x: Operacion) => {
    setO(x);
    setForm({ cuenta: x.cuenta?.id ?? "", medio: x.medio ?? "", referencia: x.referencia ?? "", notas: x.notas ?? "" });
  }, []);
  useEffect(() => {
    let vigente = true;
    api.get<Operacion>(`${RUTA_OPERACIONES}/${id}`).then((x) => vigente && poner(x)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id, poner]);
  if (error) return <Ficha titulo="Operación" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "datos", titulo: "Datos", contenido: <p className="aviso error" role="alert">{error}</p> }]} />;
  if (!o) return <p className="muted">Cargando…</p>;

  const anulada = o.estado === "Anulada";
  const edita = !anulada && gestiona(o.tipo);
  const enCaja = !!(o.caja || o.destinoCaja);
  const traspaso = o.tipo === "Traspaso";
  const campo = (que: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [que]: e.target.value }));
  const nombre = `${nombreTipo(o.tipo)} ${o.numero}`;

  async function guardar() {
    poner(await api.put<Operacion>(`${RUTA_OPERACIONES}/${id}`, { cuentaBancariaId: enCaja ? null : form.cuenta || null, medio: form.medio || null, referencia: form.referencia.trim() || null, notas: form.notas.trim() || null }));
    toast("Cambios guardados.", "ok");
    onCambio();
  }
  async function anular(motivo: string) {
    poner(await api.post<Operacion>(`${RUTA_OPERACIONES}/${id}/anular`, { motivo }));
    setAnulando(false);
    toast(`${o!.numero} anulado.`, "ok");
    onCambio();
  }

  const partidas = o.partidas.length > 0 && (
    <>
      <h3 className="seccion-ficha">Documentos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Documentos">
          <thead><tr><th>Documento</th><th>Plazo</th>{!o.tercero && <th>{o.tipo === "Pago" ? "Proveedor" : "Cliente"}</th>}<th className="num">Importe</th></tr></thead>
          <tbody>
            {o.partidas.map((p) => {
              const ruta = rutaDeDocumento(p);
              return (
                <tr key={`${p.documentoId}-${p.vencimiento}`}>
                  <td data-titulo="Documento">{ruta ? <Enlace a={ruta} className="mono entero">{p.numero}</Enlace> : <span className="mono entero">{p.numero}</span>}</td>
                  <td data-titulo="Plazo">{p.vencimiento ?? ""}</td>
                  {!o.tercero && <td data-titulo={o.tipo === "Pago" ? "Proveedor" : "Cliente"}>{p.tercero}</td>}
                  <td data-titulo="Importe" className="num">
                    <div>{eur(p.importe)}{p.importeDivisa !== null && p.divisa && <span className="dato-menor">{dineroEn(p.divisa).dinero(p.importeDivisa)}</span>}{p.diferenciaCambio !== 0 && <span className="dato-menor">Diferencia de cambio {eur(p.diferenciaCambio)}</span>}</div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </>
  );
  const conceptos = o.conceptos.length > 0 && (
    <>
      <h3 className="seccion-ficha">{o.tipo === "Apunte" ? "Conceptos" : "Gastos y ajustes"}</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Conceptos">
          <thead><tr><th>Concepto</th><th>Cuenta contable</th><th className="num">Cargo</th><th className="num">Abono</th></tr></thead>
          <tbody>
            {o.conceptos.map((c, i) => (
              <tr key={i}>
                <td data-titulo="Concepto">{c.descripcion}</td><td data-titulo="Cuenta contable" className="mono">{c.cuenta}</td><td data-titulo="Cargo" className="num">{c.cargo ? eur(c.importe) : ""}</td>
                <td data-titulo="Abono" className="num">{c.cargo ? "" : eur(c.importe)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
  const totalPartidas = o.partidas.reduce((t, p) => t + p.importe + p.diferenciaCambio, 0);

  const datos = (
    <>
      {anulada && <p className="aviso" role="note"><span>Anulado el {o.anuladaEn && fechaHora(o.anuladaEn)} por {o.anuladaPor}: {o.motivoAnulacion}.</span></p>}
      <DatosDocumento datos={[
        ["Fecha", fecha(o.fecha)],
        [o.tipo === "Pago" ? "Proveedor" : "Cliente", o.terceroId && o.tercero ? <Enlace a={`/${o.tipo === "Pago" ? "proveedores" : "clientes"}/${o.terceroId}`}>{o.tercero}</Enlace> : o.tercero],
        [traspaso ? "Origen" : o.caja ? "Caja" : "", o.caja?.nombre ?? (traspaso ? o.cuenta?.nombre : null)],
        ["Destino", o.destinoCuenta?.nombre ?? o.destinoCaja?.nombre],
        ["Cierre de caja", o.turnoCajaId && <Enlace a={`/cierres-caja/${o.turnoCajaId}`}>Ver el turno</Enlace>],
        ["Medio de pago", (!edita || enCaja) && nombreMedio(o.medio)],
        ["Cuenta bancaria", !edita && !traspaso && o.cuenta?.nombre],
        ["Referencia", !edita && o.referencia], ["Notas", !edita && o.notas],
        ["Registrado", `${o.registradoPor}, ${fechaHora(o.creadoEn)}`], ["Origen del registro", nombreOrigen(o.origen)],
      ]} />
      {edita && (
        <div className="rejilla">
          {!enCaja && !traspaso && (
            <>
              <Campo etiqueta="Cuenta bancaria" id="fo_cuenta" ancho={3}>
                <select id="fo_cuenta" value={form.cuenta} onChange={campo("cuenta")}>
                  {!o.cuenta && <option value="">Sin asignar</option>}
                  {cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}
                  {o.cuenta && !cuentas.some((c) => c.id === o.cuenta!.id) && <option value={o.cuenta.id}>{o.cuenta.nombre}</option>}
                </select>
              </Campo>
              <Campo etiqueta="Medio de pago" id="fo_medio" ancho={3}>
                <select id="fo_medio" value={form.medio} onChange={campo("medio")}>
                  {!METODOS_COBRO.some((m) => m.valor === form.medio) && <option value={form.medio}>{nombreMedio(form.medio) || "Sin asignar"}</option>}
                  {METODOS_COBRO.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}
                </select>
              </Campo>
            </>
          )}
          <Campo etiqueta="Referencia" id="fo_ref" ancho={6}><input id="fo_ref" maxLength={100} value={form.referencia} onChange={campo("referencia")} /></Campo>
          <Campo etiqueta="Notas" id="fo_notas" ancho={6}><textarea id="fo_notas" rows={2} maxLength={1000} value={form.notas} onChange={campo("notas")} /></Campo>
        </div>
      )}
      {partidas}
      {conceptos}
      <div className="totales-documento">
        {o.partidas.length > 0 && <TotalDocumento etiqueta={o.partidas.length === 1 ? "1 vencimiento" : `${o.partidas.length} vencimientos`} valor={eur(totalPartidas)} />}
        {traspaso && <TotalDocumento etiqueta="Importe traspasado" valor={eur(o.importeDestino)} />}
        {o.conceptos.map((c, i) => <TotalDocumento key={i} etiqueta={c.descripcion} valor={eur(c.cargo === (o.tipo === "Pago" || traspaso) ? c.importe : -c.importe)} />)}
        <TotalDocumento etiqueta={traspaso ? "Cargo en la cuenta de origen" : "Importe"} valor={eur(o.importe)} fuerte />
      </div>
    </>
  );

  return (
    <>
      <Ficha titulo={nombre} pestanas={[
        { id: "datos", titulo: "Datos", contenido: datos },
        { id: "contabilidad", titulo: "Contabilidad", contenido: <AsientoDocumento ruta={`${RUTA_OPERACIONES}/${id}/asiento`} version={o} etiqueta="Asiento" vacio={enCaja ? "Se contabiliza con el cierre de la caja." : "Sin contabilizar."} /> },
      ]} soloLectura={!edita} sigueAbierta onGuardar={guardar} onCerrar={onCerrar}
        subtitulo={<><strong>{eur(Math.abs(traspaso ? o.importeDestino : o.importe))}</strong>{o.tercero && <span>· {o.tercero}</span>}<span className={`pill ${anulada ? "" : "ok"}`}>{anulada ? "Anulado" : "Registrado"}</span></>}
        acciones={(
          <>
            <button type="button" className="btn small secondary" onClick={() => void descargarListado(`${RUTA_OPERACIONES}/${id}/pdf`, `${o.numero.replace(/\//g, "-")}.pdf`).catch((e: Error) => toast(e.message, "err"))}>Justificante</button>
            {edita && <button type="button" className="btn small ghost peligro" disabled={!!o.noSeAnula} title={o.noSeAnula ?? undefined} onClick={() => setAnulando(true)}>Anular</button>}
          </>
        )}
      />
      {anulando && (
        <DialogoMotivo titulo={`Anular ${o.numero}`} textoAceptar="Anular" onAceptar={anular} onCancelar={() => setAnulando(false)}>
          {o.partidas.length > 0 ? "Los documentos vuelven a quedar pendientes. " : ""}Si está contabilizado, se revierte su asiento.
        </DialogoMotivo>
      )}
    </>
  );
}

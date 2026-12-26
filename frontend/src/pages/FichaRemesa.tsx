import { useCallback, useEffect, useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DevolverAdeudos, LiquidarRemesa } from "../components/DialogosRemesa";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, Ficha } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import { guardarFichero } from "../lib/deca";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { rutaDeDocumento } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";
import {
  conMovimientos, gestionaRemesas, nombreFormato, nombreLiquidacion, nombreModalidad, RUTA_REMESAS, situacionRemesa, viva, type LineaRemesa, type ModalidadRemesa, type Remesa,
} from "../lib/remesas";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Se ha presentado, cobrado, devuelto o anulado. */
  onCambio: () => void;
}
type Dialogo = "presentar" | "anticipar" | "cobrar" | "devolver" | "quitar" | "anular";

/** Una remesa de adeudos: sus recibos, lo que ha liquidado el banco y lo que se ha devuelto. */
export function FichaRemesa({ id, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const [r, setR] = useState<Remesa | null>(null);
  const [error, setError] = useState("");
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [form, setForm] = useState({ modalidad: "Cobro" as ModalidadRemesa, notas: "" });
  const [presentacion, setPresentacion] = useState(hoyIso());
  const poner = useCallback((x: Remesa) => { setR(x); setForm({ modalidad: x.modalidad, notas: x.notas ?? "" }); setElegidas(new Set()); }, []);
  const leer = useCallback(() => api.get<Remesa>(`${RUTA_REMESAS}/${id}`), [id]);
  useEffect(() => {
    let vigente = true;
    leer().then((x) => vigente && poner(x)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [leer, poner]);
  const lineas = useMemo(() => r?.lineas ?? [], [r]);
  const marcadas = useMemo(() => lineas.filter((l) => elegidas.has(l.id)), [lineas, elegidas]);
  if (error) return <Ficha titulo="Remesa" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "adeudos", titulo: "Adeudos", contenido: <p className="aviso error" role="alert">{error}</p> }]} />;
  if (!r) return <p className="muted">Cargando…</p>;

  const puede = gestionaRemesas() && viva(r);
  const s = situacionRemesa(r.situacion);
  const [preparada, movida] = [r.situacion === "Preparada", conMovimientos(r)];
  const descuento = r.modalidad === "Descuento";
  const conPendientes = r.porCobrar > 0;

  function tras(x: Remesa, aviso: string) { poner(x); setDialogo(null); toast(aviso, "ok"); onCambio(); }
  const enviar = async (que: string, cuerpo: object, aviso: string) => tras(await api.post<Remesa>(`${RUTA_REMESAS}/${id}/${que}`, cuerpo), aviso);
  const probar = (que: Promise<unknown>) => { que.catch((e: Error) => { setDialogo(null); toast(e.message, "err"); }); };
  async function descargar() {
    const f = await api.get<{ nombreArchivo: string; contenido: string }>(`${RUTA_REMESAS}/${id}/fichero`);
    guardarFichero(new Blob([f.contenido], { type: "application/octet-stream" }), f.nombreArchivo);
  }
  async function guardar() { tras(await api.put<Remesa>(`${RUTA_REMESAS}/${id}`, { modalidad: form.modalidad, notas: form.notas.trim() || null }), "Cambios guardados."); }

  const estado = (l: LineaRemesa) => (l.estado === "Devuelta" ? <span className="pill err">Devuelto</span> : l.estado === "Anulada" ? <span className="pill">Anulado</span> : l.movimientoId ? <span className="pill ok">Cobrado</span> : <span className="pill">Pendiente</span>);
  const marcables = lineas.filter((l) => l.estado === "Incluida").map((l) => l.id);
  const conDevueltos = r.devueltos > 0;
  const adeudos = (
    <>
      {r.motivoAnulacion && <p className="aviso" role="note"><span>Anulada: {r.motivoAnulacion}.</span></p>}
      {marcadas.length > 0 && (
        <div className="barra-elegidos" role="toolbar" aria-label="Con los adeudos seleccionados">
          <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionado" : "seleccionados"} · {eur(redondear(marcadas.reduce((t, l) => t + l.importe, 0)))}</strong>
          <button type="button" className="btn small" onClick={() => setDialogo("devolver")}>Registrar devolución</button>
          {preparada && !movida && marcadas.length < marcables.length && <button type="button" className="btn small secondary" onClick={() => setDialogo("quitar")}>Quitar de la remesa</button>}
          <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
        </div>
      )}
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Adeudos">
          <thead>
            <tr>
              {puede && <th><MarcaFilas claves={marcables} elegidos={elegidas} onMarcar={(c, m) => setElegidas((e) => marcarFilas(e, c, m))} etiqueta="Seleccionar todos" /></th>}
              <th>Documento</th><th>Cliente</th><th>Vencimiento</th><th>Cargo</th><th>{r.formato === "SepaXml" ? "Mandato" : "Cuenta de cargo"}</th><th>Situación</th>{conDevueltos && <th className="num">Gastos</th>}<th className="num">Importe</th>
            </tr>
          </thead>
          <tbody>
            {lineas.map((l) => {
              const ruta = rutaDeDocumento({ tipo: l.tipoDocumento, documentoId: l.documentoId });
              return (
                <tr key={l.id}>
                  {puede && <td>{l.estado === "Incluida" && <MarcaFilas claves={[l.id]} elegidos={elegidas} onMarcar={(c, m) => setElegidas((e) => marcarFilas(e, c, m))} etiqueta={`Seleccionar ${l.descripcion}`} />}</td>}
                  <td data-titulo="Documento"><div>{ruta ? <Enlace a={ruta} className="mono entero">{l.referencia}</Enlace> : <span className="mono entero">{l.referencia}</span>}{l.totalVencimientos > 1 && <span className="dato-menor">Plazo {l.numeroVencimiento} de {l.totalVencimientos}</span>}</div></td>
                  <td data-titulo="Cliente">{l.clienteId ? <Enlace a={`/clientes/${l.clienteId}`}>{l.clienteNombre}</Enlace> : l.clienteNombre}</td>
                  <td data-titulo="Vencimiento">{fecha(l.fechaVencimiento)}</td><td data-titulo="Cargo">{fecha(l.fechaCargo)}</td>
                  <td data-titulo={r.formato === "SepaXml" ? "Mandato" : "Cuenta de cargo"}>
                    {r.formato === "SepaXml" ? <div><span className="mono entero">{l.mandatoReferencia}</span>{l.secuencia && <span className="dato-menor">{l.secuencia}</span>}</div> : <span className="mono entero">{l.iban}</span>}
                  </td>
                  <td data-titulo="Situación" className="situacion-oferta">
                    <div>
                      {estado(l)}
                      {l.estado === "Devuelta" && (
                        <span className="dato-menor">
                          {[l.fechaDevolucion && fecha(l.fechaDevolucion), l.codigoDevolucion, l.motivoDevolucion].filter(Boolean).join(" · ")}
                          {l.revisarMandato && l.clienteId && <> · <Enlace a={`/clientes/${l.clienteId}`}>Revisar mandato</Enlace></>}
                        </span>
                      )}
                      {puede && l.estado === "Devuelta" && !l.operacionDevolucionId && l.gastosDevolucion === 0 && <button type="button" className="enlace" onClick={() => probar(enviar(`lineas/${l.id}/restituir`, {}, `${l.descripcion} restituido.`))}>Deshacer</button>}
                    </div>
                  </td>
                  {conDevueltos && <td data-titulo="Gastos" className="num"><div>{l.gastosDevolucion > 0 && eur(l.gastosDevolucion)}{l.gastosRepercutidos && <span className="dato-menor">Reclamados</span>}</div></td>}
                  <td data-titulo="Importe" className="num">{l.estado === "Incluida" ? <strong>{eur(l.importe)}</strong> : <s className="muted">{eur(l.importe)}</s>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta={lineas.length === 1 ? "1 adeudo" : `${lineas.length} adeudos`} valor={eur(r.nominal)} />
        {conDevueltos && <TotalDocumento etiqueta="Devuelto" valor={eur(-r.devuelto)} />}
        {viva(r) && movida && conPendientes && <TotalDocumento etiqueta="Pendiente de cobro" valor={eur(r.porCobrar)} />}
        <TotalDocumento etiqueta="Total" valor={eur(r.total)} fuerte />
      </div>
    </>
  );

  const liquidacion = (
    <>
      <DatosDocumento datos={[
        ["Generada", fecha(r.creadoEn)], ["Presentada", r.fechaPresentacion && fecha(r.fechaPresentacion)], ["Anticipada", r.fechaAnticipo && fecha(r.fechaAnticipo)], ["Cobrada", r.fechaCobro && fecha(r.fechaCobro)],
        ["Cuenta de abono", r.cuentaBancariaId ? <Enlace a={`/cuentas-bancarias/${r.cuentaBancariaId}`}>{r.cuenta}</Enlace> : r.ibanAbono && <span className="mono">{r.ibanAbono}</span>],
        ["Formato", nombreFormato(r)], ["Fichero", <span className="mono" key="f">{r.nombreArchivo}</span>], ["Modalidad", (!puede || movida) && nombreModalidad(r.modalidad)],
      ]} />
      <h3 className="seccion-ficha">Movimientos del banco</h3>
      {r.liquidaciones.length === 0 ? <p className="vacio-ficha">Sin movimientos.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Movimientos del banco">
            <thead><tr><th>Fecha</th><th>Movimiento</th><th>Operación</th><th className="num">Adeudos</th><th className="num">Nominal</th><th className="num">Intereses</th><th className="num">Comisiones</th><th className="num">Abono en cuenta</th></tr></thead>
            <tbody>
              {r.liquidaciones.map((l) => (
                <tr key={l.operacionId}>
                  <td data-titulo="Fecha">{fecha(l.fecha)}</td><td data-titulo="Movimiento">{nombreLiquidacion(l.tipo)}</td>
                  <td data-titulo="Operación"><Enlace a={l.tipo === "Anticipo" ? `/movimientos-tesoreria/${l.operacionId}` : `/cobros/${l.operacionId}`} className="mono entero">{l.operacion}</Enlace></td>
                  <td data-titulo="Adeudos" className="num">{l.adeudos}</td><td data-titulo="Nominal" className="num">{eur(l.nominal)}</td><td data-titulo="Intereses" className="num">{l.intereses > 0 && eur(l.intereses)}</td>
                  <td data-titulo="Comisiones" className="num">{l.comisiones > 0 && eur(l.comisiones)}</td><td data-titulo="Abono en cuenta" className="num"><strong>{eur(l.liquido)}</strong></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {r.facturas.length > 0 && (
        <>
          <h3 className="seccion-ficha">Facturas de la entidad</h3>
          <div className="tabla-desplazable">
            <table className="tabla-ficha" aria-label="Facturas de la entidad">
              <thead><tr><th>Fecha</th><th>Factura</th><th className="num">Total</th></tr></thead>
              <tbody>{r.facturas.map((f) => <tr key={f.gastoId}><td data-titulo="Fecha">{fecha(f.fecha)}</td><td data-titulo="Factura"><Enlace a={`/facturas-compra/${f.gastoId}`} className="mono">{f.numero}</Enlace></td><td data-titulo="Total" className="num">{eur(f.total)}</td></tr>)}</tbody>
            </table>
          </div>
        </>
      )}
      {puede && (
        <div className="rejilla">
          {!movida && (
            <Campo etiqueta="Modalidad" id="fr_modalidad" ancho={2}>
              <select id="fr_modalidad" value={form.modalidad} onChange={(e) => setForm((f) => ({ ...f, modalidad: e.target.value as ModalidadRemesa }))}><option value="Cobro">Al cobro</option><option value="Descuento">Al descuento</option></select>
            </Campo>
          )}
          <Campo etiqueta="Notas" id="fr_notas" ancho={6}><textarea id="fr_notas" rows={2} maxLength={500} value={form.notas} onChange={(e) => setForm((f) => ({ ...f, notas: e.target.value }))} /></Campo>
        </div>
      )}
      {!puede && r.notas && <DatosDocumento datos={[["Notas", r.notas]]} />}
    </>
  );

  // Lo siguiente que toca hacer es el botón principal.
  const siguiente = !puede || !conPendientes ? null : descuento && !r.fechaAnticipo ? "anticipar" : "cobrar";
  return (
    <>
      <Ficha titulo={`Remesa de adeudos ${r.numero}`} soloLectura={!puede} sigueAbierta onGuardar={guardar} onCerrar={onCerrar}
        pestanas={[{ id: "adeudos", titulo: "Adeudos", contenido: adeudos }, { id: "liquidacion", titulo: "Liquidación", contenido: liquidacion }]}
        subtitulo={<><strong>{eur(r.total)}</strong>{r.cuenta && <span>· {r.cuenta}</span>}<span>· {nombreModalidad(r.modalidad)}</span><span className={`pill ${s.clase}`}>{s.nombre}</span></>}
        principal={siguiente ? { texto: siguiente === "anticipar" ? "Registrar anticipo" : "Registrar cobro", onHacer: () => setDialogo(siguiente) } : undefined}
        acciones={(
          <>
            <button type="button" className="btn small secondary" onClick={() => probar(descargar())}>Descargar fichero</button>
            <button type="button" className="btn small secondary" onClick={() => probar(descargarListado(`${RUTA_REMESAS}/${id}/pdf`, `remesa-${r.numero}.pdf`))}>Imprimir</button>
            {puede && preparada && <button type="button" className="btn small secondary" onClick={() => setDialogo("presentar")}>Marcar presentada</button>}
            {puede && r.situacion === "Presentada" && !movida && <button type="button" className="btn small ghost" onClick={() => probar(enviar("presentar", { quitar: true }, "La remesa vuelve a estar preparada."))}>Deshacer presentación</button>}
            {puede && !movida && !conDevueltos && <button type="button" className="btn small ghost peligro" onClick={() => setDialogo("anular")}>Anular</button>}
          </>
        )}
      />
      {(dialogo === "anticipar" || dialogo === "cobrar") && (
        <LiquidarRemesa remesa={r} tipo={dialogo === "anticipar" ? "Anticipo" : "Cobro"} onCerrar={() => setDialogo(null)} onHecho={(x) => tras(x, dialogo === "anticipar" ? "Anticipo registrado." : "Cobro registrado.")} />
      )}
      {dialogo === "devolver" && <DevolverAdeudos remesa={r} lineas={marcadas} onCerrar={() => setDialogo(null)} onHecho={() => probar(leer().then((x) => tras(x, "Devolución registrada.")))} />}
      {dialogo === "presentar" && (
        <Modal titulo={`Presentación de la remesa ${r.numero}`} ancho={420} textoGuardar="Marcar presentada" onGuardar={() => enviar("presentar", { fecha: presentacion || null }, "Remesa presentada.")} onCerrar={() => setDialogo(null)}>
          <Campo etiqueta="Fecha de presentación" id="fr_presentacion" ancho={6}><input id="fr_presentacion" type="date" value={presentacion} onChange={(e) => setPresentacion(e.target.value)} /></Campo>
        </Modal>
      )}
      {dialogo === "quitar" && (
        <Confirmacion titulo="Quitar de la remesa" textoAceptar="Quitar" onCancelar={() => setDialogo(null)}
          onAceptar={() => { probar(enviar("quitar", { adeudos: marcadas.map((l) => l.id) }, r.formato === "SepaXml" ? "Fichero actualizado. Descárgalo de nuevo." : "Adeudos quitados.")); }}>
          {marcadas.length === 1 ? "El vencimiento vuelve" : `Los ${marcadas.length} vencimientos vuelven`} a la cartera pendiente y el fichero cambia.
        </Confirmacion>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular la remesa ${r.numero}`} textoAceptar="Anular" onAceptar={(motivo) => enviar("anular", { motivo }, `Remesa ${r.numero} anulada.`)} onCancelar={() => setDialogo(null)}>
          Sus vencimientos se pueden remesar de nuevo.
        </DialogoMotivo>
      )}
    </>
  );
}

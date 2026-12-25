import { useEffect, useMemo, useState, type ReactNode } from "react";
import { AbonarDevolucion } from "../components/AbonarDevolucion";
import { useMaestrosVenta } from "../components/CabeceraVenta";
import { CamposDevolucion, CamposTextos, CamposTransporte } from "../components/DatosDevolucion";
import { DescripcionLinea } from "../components/DescripcionLinea";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { TotalDocumento } from "../components/TotalDocumento";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasDevolucion } from "../components/LineasDevolucion";
import { Modal } from "../components/Modal";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { api } from "../lib/cliente";
import {
  cuerpoDevolucion, ESTADOS_DEVOLUCION, faltaEnDevolucion, formularioDeDevolucion, nombreDestino, useDevolvible, useMotivosIncidencia, type DevolucionAbonada, type DevolucionVenta, type FormularioDevolucion, type FuenteDevolvible, type LineaDevolvible,
} from "../lib/devolucionesVenta";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, monedaDe, textoMoneda } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Una devolución: qué ha vuelto, de qué documentos, adónde ha ido y con qué se ha abonado. Mientras no llega se puede cambiar entera. */
export function FichaDevolucionVenta({ id, onCerrar, onCambio }: Props) {
  const [devolucion, setDevolucion] = useState<DevolucionVenta | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<DevolucionVenta>(`/devoluciones-venta/${id}`).then((d) => vigente && setDevolucion(d)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id]);
  if (!devolucion) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Devolución" pestanas={[{ id: "devolucion", titulo: "Devolución", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Devolucion devolucion={devolucion} onCerrar={onCerrar} onCambio={(d) => { setDevolucion(d); onCambio(); }} />;
}

function Devolucion({ devolucion: d, onCerrar, onCambio }: { devolucion: DevolucionVenta; onCerrar: () => void; onCambio: (cambiada: DevolucionVenta) => void }) {
  const toast = useToast();
  const puede = sesion.tienePermiso("factura.emitir");
  const edita = puede && d.estado !== "Anulada";
  const porRecibir = d.estado === "PorRecibir";
  const [form, setForm] = useState<FormularioDevolucion>(() => formularioDeDevolucion(d));
  const [dialogo, setDialogo] = useState<"recibir" | "abonar" | "cerrar" | "anular" | "enviar" | null>(null);
  const [devolvibles, setDevolvibles] = useState<LineaDevolvible[]>([]);
  const [motivos] = useMotivosIncidencia();
  const maestros = useMaestrosVenta(edita);
  useEffect(() => setForm(formularioDeDevolucion(d)), [d]);
  const poner = (cambio: Partial<FormularioDevolucion>) => setForm((f) => ({ ...f, ...cambio }));
  const cambiada = edita && JSON.stringify(cuerpoDevolucion(form, porRecibir)) !== JSON.stringify(cuerpoDevolucion(formularioDeDevolucion(d), porRecibir));

  async function guardar(): Promise<DevolucionVenta> {
    const falta = porRecibir ? faltaEnDevolucion(form, motivos, devolvibles) : motivos.find((m) => m.id === form.motivoId)?.pideExplicacion && !form.explicacion.trim() ? "El motivo exige una explicación." : null;
    if (falta) throw new ErrorFicha(falta, "devolucion");
    const guardada = await api.put<DevolucionVenta>(`/devoluciones-venta/${d.id}`, cuerpoDevolucion(form, porRecibir));
    onCambio(guardada);
    toast("Devolución guardada.", "ok");
    return guardada;
  }
  /** Lo escrito se guarda antes de recibirla o abonarla. */
  const antes = (que: "recibir" | "abonar") => async () => { if (cambiada) await guardar(); setDialogo(que); };
  const hacer = (que: "cerrar" | "reabrir" | "anular", mensaje: string) => async (motivo?: string) => {
    onCambio(await api.post<DevolucionVenta>(`/devoluciones-venta/${d.id}/${que}`, motivo ? { motivo } : undefined));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const reabrir = () => hacer("reabrir", "Pendiente de abonar de nuevo.")().catch((e: Error) => toast(e.message, "err"));
  const abonada = (r: DevolucionAbonada) => {
    onCambio(r.devolucion);
    setDialogo(null);
    const hechas = r.abonos.map((a) => a.numero).join(", ");
    if (r.error) toast(`${hechas ? `Emitida ${hechas} con incidencias: ` : ""}${r.error}`, "err");
    else toast(r.abonos.length === 1 ? `Emitida la rectificativa ${hechas}.` : `Emitidas las rectificativas ${hechas}.`, "ok");
  };
  const imprimir = (mas = "") => descargarListado(`/devoluciones-venta/${d.id}/pdf${mas}`, `Devolucion-${d.numeroCompleto.replace(/\//g, "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  const { dinero } = dineroEn(d.divisa);
  const estado = ESTADOS_DEVOLUCION[d.estado];
  const datos: [string, ReactNode][] = [
    ["Cliente", d.clienteId ? <Enlace a={`/clientes/${d.clienteId}`}>{d.clienteNombre}</Enlace> : d.clienteNombre],
    ["Facturar a", d.facturarAId && <Enlace a={`/clientes/${d.facturarAId}`}>{d.facturarANombre}</Enlace>],
    ["Fecha", fecha(d.fecha)],
    ["Recibido el", d.fechaRecepcion && fecha(d.fechaRecepcion)],
    ["Entró en", !porRecibir && d.almacenNombre && <Enlace a={`/almacenes/${d.almacenId}`}>{d.almacenNombre}</Enlace>],
    [d.albaranes.length === 1 ? "Albarán" : "Albaranes", d.albaranes.length > 0 && <DocumentosEnlazados documentos={d.albaranes} base="/albaranes" />],
    [d.facturas.length === 1 ? "Factura" : "Facturas", d.facturas.length > 0 && <DocumentosEnlazados documentos={d.facturas} base="/facturas" />],
    ["Reclamación", d.reclamacion && <DocumentosEnlazados documentos={[d.reclamacion]} base="/reclamaciones" />],
    ["Divisa", textoMoneda(d)],
    ...(edita ? [] : [["Motivo", d.motivoNombre], ["Descripción", d.explicacion], ["Referencia del cliente", d.referencia]] as [string, ReactNode][]),
  ];

  return (
    <ContextoMoneda.Provider value={monedaDe(d)}>
      <Ficha titulo={`Devolución ${d.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={async () => void (await guardar())}
        principal={!edita ? undefined : porRecibir ? { texto: "Recibir", onHacer: antes("recibir") } : d.estado === "PorAbonar" ? { texto: "Abonar", onHacer: antes("abonar") } : undefined}
        subtitulo={<><span>{d.clienteNombre}</span><span>· {fecha(d.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {edita && d.abonos.length === 0 && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && d.estado === "PorAbonar" && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin abono</button>}
            {edita && d.estado === "SinAbono" && <button type="button" className="btn small terciario" onClick={() => void reabrir()}>Volver a abrir</button>}
            {puede && d.estado !== "Anulada" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            {nombreDeIdioma(d.idioma) && <button type="button" className="btn small terciario" onClick={() => void imprimir(EN_ESPANOL)}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={() => void imprimir()}>Imprimir</button>
            <OtrosDisenos tipo="DevolucionVenta" onElegir={(diseno) => void imprimir(`?diseno=${diseno}`)} />
          </>
        }
        pestanas={[
          {
            id: "devolucion", titulo: "Devolución",
            contenido: (
              <>
                {d.estado === "Anulada" && <p className="aviso error" role="note">Anulada el {fechaHora(d.cerradaEn)}: {d.motivoCierre}. {d.fechaRecepcion ? "Entrada en almacén anulada." : "No recibida."}</p>}
                {d.estado === "SinAbono" && <p className="aviso" role="note">Cerrada sin abono el {fechaHora(d.cerradaEn)}: {d.motivoCierre}.</p>}
                {d.estado === "Descontada" && <p className="aviso" role="note">Albarán sin facturar: la cantidad devuelta se ha descontado de lo pendiente de facturar. No procede abono.</p>}
                <DatosDocumento datos={datos} />
                {edita && <CamposDevolucion form={form} poner={poner} motivos={motivos} almacenes={maestros.almacenes} de={d} />}
                <h3 className="seccion-ficha">{porRecibir ? "Mercancía pendiente de recibir" : "Mercancía recibida"}</h3>
                {porRecibir && edita ? <PorLlegar onLeido={setDevolvibles} devolucion={d} form={form} poner={poner} motivos={motivos} /> : <Leidas devolucion={d} />}
                {d.abonos.length > 0 && (
                  <>
                    <h3 className="seccion-ficha">Abono</h3>
                    <table className="tabla-ficha tabla-abonos" aria-label="Abono">
                      <thead><tr><th>Factura</th><th>Fecha</th><th className="num">Total</th></tr></thead>
                      <tbody>
                        {d.abonos.map((a) => (
                          <tr key={a.id}><td data-titulo="Factura"><Enlace a={`/facturas/${a.id}`} className="mono entero">{a.numero}</Enlace></td><td data-titulo="Fecha">{fecha(a.fecha)}</td><td data-titulo="Total" className="num">{dineroEn(a.divisa).dinero(a.total)}</td></tr>
                        ))}
                      </tbody>
                    </table>
                    {d.basePorAbonar > 0 && <p className="nota-corregida">Pendiente de abonar {dinero(d.basePorAbonar)} sin impuestos.</p>}
                  </>
                )}
              </>
            ),
          },
          {
            id: "transporte", titulo: "Transporte",
            contenido: edita ? <CamposTransporte form={form} poner={poner} transportistas={maestros.transportistas} /> : d.transportistaNombre || d.matricula || d.bultos ? (
              <DatosDocumento datos={[["Transportista", d.transportistaId && <Enlace a={`/transportistas/${d.transportistaId}`}>{d.transportistaNombre}</Enlace>], ["Matrícula", d.matricula], ["Bultos", d.bultos]]} />
            ) : <p className="vacio-ficha">Sin datos del transporte.</p>,
          },
          { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="Devolucion" id={d.id} version={`${d.estado}${d.abonos.length}`} /> },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? <CamposTextos form={form} poner={poner} /> : d.observaciones || d.notasInternas ? (
              <>
                {d.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{d.observaciones}</p></>}
                {d.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{d.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
        ]} />
      {dialogo === "recibir" && <Recibir devolucion={d} onCerrar={() => setDialogo(null)} onHecho={(r) => { onCambio(r); setDialogo(null); toast(r.estado === "PorAbonar" ? "Recibida. Pendiente de abonar." : "Recibida.", "ok"); }} />}
      {dialogo === "abonar" && <AbonarDevolucion devolucion={d} onCerrar={() => setDialogo(null)} onHecho={abonada} />}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${d.numeroCompleto} sin abono`} textoAceptar="Cerrar sin abono" onAceptar={hacer("cerrar", "Devolución cerrada sin abono.")} onCancelar={() => setDialogo(null)}>
          {d.abonos.length > 0 ? "El importe pendiente" : "La devolución"} no se abonará. La mercancía recibida permanece en el almacén. La devolución se puede reabrir.
        </DialogoMotivo>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${d.numeroCompleto}`} textoAceptar="Anular" onAceptar={hacer("anular", "Devolución anulada.")} onCancelar={() => setDialogo(null)}>
          {porRecibir ? "Devolución no realizada." : "Se anula la entrada en almacén y la cantidad descontada vuelve a quedar pendiente de facturar."} La devolución conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`la devolución ${d.numeroCompleto}`} ruta={`/devoluciones-venta/${d.id}`} idioma={d.idioma} onCerrar={() => setDialogo(null)} />}
    </ContextoMoneda.Provider>
  );
}

/** Lo que lleva mientras no ha llegado: lo de sus documentos y, si se pide, todo lo que tiene el cliente. */
function PorLlegar({ devolucion: d, form, poner, motivos, onLeido }: { onLeido: (lineas: LineaDevolvible[]) => void; devolucion: DevolucionVenta; form: FormularioDevolucion; poner: (cambio: Partial<FormularioDevolucion>) => void; motivos: Parameters<typeof LineasDevolucion>[0]["motivos"] }) {
  const [todo, setTodo] = useState(false);
  const [texto, setTexto] = useState("");
  const fuentes = useMemo<FuenteDevolvible[]>(() => {
    const suyos = new Map(d.lineas.map((l): [string, FuenteDevolvible] => { const id = l.albaranId ?? l.facturaId ?? ""; return [id, { que: l.albaranId ? "albaranId" : "facturaId", id }]; }));
    return [...suyos.values(), ...(todo && d.clienteId ? [{ que: "clienteId" as const, id: d.clienteId }] : [])];
  }, [d, todo]);
  const { leido, error } = useDevolvible(fuentes, texto);
  useEffect(() => { if (leido) onLeido(leido.lineas); }, [leido, onLeido]);
  return (
    <>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {todo ? (
        <div className="acciones-lista filtros-lista">
          <input className="buscador" type="search" aria-label="Buscar en los artículos entregados" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
        </div>
      ) : d.clienteId && <p><button type="button" className="btn small secondary" onClick={() => setTodo(true)}>Ver todos los artículos entregados</button></p>}
      <LineasDevolucion devolvibles={leido?.lineas ?? []} partes={form.partes} onCambio={(partes) => poner({ partes })} motivos={motivos} motivoId={form.motivoId} />
    </>
  );
}

/** Lo que ha vuelto, de dónde salió, adónde ha ido y qué se ha hecho con su importe. */
function Leidas({ devolucion: d }: { devolucion: DevolucionVenta }) {
  const { dinero, unitario } = dineroEn(d.divisa);
  const conDescuento = d.lineas.some((l) => l.porcentajeDescuento);
  const comoQueda = (l: DevolucionVenta["lineas"][number]) => [
    l.cantidadDescontada > 0 && `${cantidad(l.cantidadDescontada)} sin facturar`, l.cantidadAbonada > 0 && `${cantidad(l.cantidadAbonada)} ${l.cantidadAbonada === 1 ? "abonada" : "abonadas"}`,
    l.porAbonar > 0 && (d.estado === "PorAbonar" ? `${cantidad(l.porAbonar)} pendiente de abonar` : d.estado === "SinAbono" && `${cantidad(l.porAbonar)} sin abono`),
  ].filter(Boolean).join(" · ");
  const conComoQueda = d.lineas.some((l) => comoQueda(l));
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Mercancía recibida">
          <thead><tr><th>Artículo</th><th>Entregado con</th><th className="num">Cantidad</th><th className="num">Precio</th>{conDescuento && <th className="num">Dto. %</th>}<th className="num">Base</th>{conComoQueda && <th>Resultado</th>}</tr></thead>
          <tbody>
            {d.lineas.map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    <DescripcionLinea linea={l} a={l.productoId && `/productos/${l.productoId}`} />
                    <span className="dato-menor">{nombreDestino(l.destino)}{l.lote && <>, lote <span className="mono">{l.lote}</span></>}{l.motivoNombre && `. ${l.motivoNombre}`}</span>
                  </div>
                </td>
                <td data-titulo="Entregado con">{l.albaranId ? <Enlace a={`/albaranes/${l.albaranId}`} className="mono entero">{l.albaranNumero}</Enlace> : <Enlace a={`/facturas/${l.facturaId}`} className="mono entero">{l.facturaNumero}</Enlace>}</td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                <td data-titulo="Precio" className="num">{l.precioUnitario === null ? "" : unitario(l.precioUnitario, 6)}</td>
                {conDescuento && <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>}
                <td data-titulo="Base" className="num">{l.precioUnitario === null ? "" : dinero(l.base)}</td>
                {conComoQueda && <td data-titulo="Resultado">{comoQueda(l)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta="Valor, sin impuestos" valor={dinero(d.base)} fuerte={d.basePorAbonar === 0 || d.basePorAbonar === d.base} />
        {d.basePorAbonar > 0 && d.basePorAbonar !== d.base && <TotalDocumento etiqueta="Pendiente de abonar" valor={dinero(d.basePorAbonar)} fuerte />}
      </div>
    </>
  );
}

/** Ha llegado: entra en el almacén el día que se diga. */
function Recibir({ devolucion: d, onHecho, onCerrar }: { devolucion: DevolucionVenta; onHecho: (recibida: DevolucionVenta) => void; onCerrar: () => void }) {
  const [dia, setDia] = useState(hoyIso());
  return (
    <Modal titulo={`Recibir ${d.numeroCompleto}`} textoGuardar="Recibir" onCerrar={onCerrar} onGuardar={async () => onHecho(await api.post<DevolucionVenta>(`/devoluciones-venta/${d.id}/recibir`, { fecha: dia || null }))}>
      <p>{d.lineas.every((l) => l.destino === "NoVuelve") ? "Sin entrada en almacén." : `Entrada en ${d.almacenNombre ?? "el almacén de origen"}.`} Las cantidades sin facturar se descuentan de lo pendiente de facturar. El resto queda pendiente de abono.</p>
      <div className="rejilla"><Campo etiqueta="Recibido el" id="dr_fecha" ancho={2}><input id="dr_fecha" type="date" min={d.fecha} max={hoyIso()} value={dia} onChange={(e) => setDia(e.target.value)} /></Campo></div>
    </Modal>
  );
}

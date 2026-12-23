import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { SelectorCentroCoste } from "../components/CentroCoste";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { DescripcionLinea } from "../components/DescripcionLinea";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { TotalDocumento } from "../components/EditorLineasVenta";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { FacturarAlbaranes } from "../components/FacturarAlbaranes";
import { Campo, Ficha, SelectorMaestro } from "../components/Ficha";
import { SelectorIva } from "../components/SelectorIva";
import { abierto, baseEscrita, cuerpoAlbaran, ESTADOS_ALBARAN, facturable, formularioDeAlbaran, type AlbaranVenta, type FormularioAlbaran, type LineaAlbaran } from "../lib/albaranesVenta";
import { textoCentro, useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { INCOTERMS, PORTES } from "../lib/comercioExterior";
import { cantidad, eur, eurPrecio, fecha, fechaHora } from "../lib/format";
import { etiquetaCorta, impuestosDeVenta, nombreImpuesto, useImpuestos } from "../lib/impuestos";
import { descargarListado } from "../lib/listadoTerceros";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente, CondicionPortes, Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import type { Transportista } from "../lib/transportistas";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Un albarán de venta: lo que se entregó con sus lotes y sus precios, cómo se envió y qué facturas lo cobran. Mientras tenga algo por facturar se puede cambiar. */
export function FichaAlbaranVenta({ id, onCerrar, onCambio }: Props) {
  const [albaran, setAlbaran] = useState<AlbaranVenta | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<AlbaranVenta>(`/albaranes-venta/${id}`).then(setAlbaran), [id]);
  useEffect(() => {
    let vigente = true;
    api.get<AlbaranVenta>(`/albaranes-venta/${id}`).then((a) => vigente && setAlbaran(a)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!albaran) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Albarán de venta" pestanas={[{ id: "albaran", titulo: "Albarán", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Albaran albaran={albaran} onCerrar={onCerrar} onCambio={(a) => { if (a) setAlbaran(a); else void leer(); onCambio(); }} />;
}

function Albaran({ albaran: a, onCerrar, onCambio }: { albaran: AlbaranVenta; onCerrar: () => void; onCambio: (cambiado?: AlbaranVenta) => void }) {
  const toast = useToast();
  const ir = useIr();
  const riesgo = useControlRiesgo();
  const puede = sesion.tienePermiso("factura.emitir");
  const edita = puede && abierto(a.estado);
  const [form, setForm] = useState<FormularioAlbaran>(() => formularioDeAlbaran(a));
  useEffect(() => setForm(formularioDeAlbaran(a)), [a]);
  const [dialogo, setDialogo] = useState<"anular" | "cerrar" | "enviar" | "facturar" | null>(null);
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [conPrecios, setConPrecios] = useState(false);
  const centros = useCentrosCoste();
  const { impuestos } = useImpuestos(edita);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  useEffect(() => {
    // Cómo quiere sus albaranes el cliente: es como se imprimen si no se dice otra cosa.
    api.get<Cliente>(`/clientes/${a.clienteId}`).then((c) => setConPrecios(!!c?.albaranValorado)).catch(() => undefined);
  }, [a.clienteId]);
  useEffect(() => {
    if (!edita) return;
    api.get<Opcion[]>("/comerciales").then((l) => setComerciales(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<Transportista[]>("/transportistas").then((l) => setTransportistas(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, [edita]);

  const set = <K extends keyof FormularioAlbaran>(campo: K, valor: FormularioAlbaran[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setPrecio = (l: LineaAlbaran, cambio: Partial<FormularioAlbaran["precios"][string]>) => setForm((f) => ({ ...f, precios: { ...f.precios, [l.id]: { ...f.precios[l.id], ...cambio } } }));
  const cambiado = edita && JSON.stringify(form) !== JSON.stringify(formularioDeAlbaran(a));
  const sinPrecio = a.lineas.filter((l) => (l.cantidadFacturada === 0 && edita ? baseEscrita(l, form.precios[l.id]) : l.precioUnitario) === null).length;

  async function guardar() {
    const guardado = await api.put<AlbaranVenta>(`/albaranes-venta/${a.id}`, cuerpoAlbaran(form, a));
    onCambio(guardado);
    return guardado;
  }
  async function facturar() {
    // Lo que se ha escrito se guarda antes: la factura lleva los precios del albarán.
    const listo = cambiado ? await guardar() : a;
    if (!facturable(listo.estado)) throw new Error("Pon el precio de todas las líneas antes de facturarlo.");
    setDialogo("facturar");
  }
  const hacer = (que: "anular" | "cerrar" | "reabrir", mensaje: string) => async (motivo?: string) => {
    onCambio(await api.post<AlbaranVenta>(`/albaranes-venta/${a.id}/${que}`, motivo ? { motivo } : undefined));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const reabrir = () => hacer("reabrir", "Vuelve a estar por facturar.")().catch((e: Error) => toast(e.message, "err"));
  const imprimir = (valorado: boolean) => descargarListado(`/albaranes-venta/${a.id}/pdf?valorado=${valorado}`, `Albaran-${a.numeroCompleto.replace(/\//g, "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  const estado = ESTADOS_ALBARAN[a.estado];
  const nombreIncoterm = (codigo: string | null) => codigo && `${codigo} · ${INCOTERMS.find((i) => i.codigo === codigo)?.nombre ?? ""}`.replace(/ · $/, "");
  const centro = centros.find((c) => c.id === a.centroCosteId);
  const lista = (datos: [string, ReactNode][]) => <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>;
  const suyos: [string, ReactNode][] = [
    ["Cliente", <Enlace a={`/clientes/${a.clienteId}`}>{a.clienteNombre}</Enlace>], ["Fecha", fecha(a.fecha)],
    ["Almacén", a.almacenId && <Enlace a={`/almacenes/${a.almacenId}`}>{a.almacenNombre ?? "Almacén"}</Enlace>],
    [a.pedidos.length === 1 ? "Pedido" : "Pedidos", a.pedidos.length > 0 && <DocumentosEnlazados documentos={a.pedidos} base="/pedidos-venta" />],
    [a.facturas.length === 1 ? "Factura" : "Facturas", a.facturas.length > 0 && <DocumentosEnlazados documentos={a.facturas} base="/facturas" />],
    ["Sin facturar", a.basePendiente !== 0 && a.basePendiente !== a.base && eur(a.basePendiente)],
  ];

  const tipoDe = (codigo: string) => {
    const d = a.totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta({ codigo, porcentaje: d.porcentaje }) : codigo;
  };
  const facturado = a.lineas.some((l) => l.cantidadFacturada > 0) && a.estado !== "Facturado";
  const lotesDe = (l: LineaAlbaran) => l.lotes.map((x) => (l.kit || l.lotes.length > 1 ? `${x.lote} (${cantidad(x.cantidad)})` : x.lote)).join(", ");
  const lineas = (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Lo que se entregó">
        <thead>
          <tr><th>Artículo</th><th className="num">Cantidad</th>{facturado && <th className="num">Facturado</th>}<th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(a.lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th></tr>
        </thead>
        <tbody>
          {a.lineas.map((l) => {
            const p = form.precios[l.id];
            const seCambia = edita && l.cantidadFacturada === 0 && !!p;
            const base = seCambia ? baseEscrita(l, p) : l.precioUnitario === null ? null : l.base;
            return (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    <DescripcionLinea linea={l} a={l.productoId && `/productos/${l.productoId}`} />
                    {l.lotes.length > 0 && <span className="dato-menor">Lote <span className="mono">{lotesDe(l)}</span></span>}
                  </div>
                </td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                {facturado && <td data-titulo="Facturado" className="num">{l.cantidadFacturada ? cantidad(l.cantidadFacturada) : ""}</td>}
                {seCambia ? (
                  <>
                    <td data-titulo="Precio" className="num"><input type="number" step="any" min={0} className="num" aria-label={`Precio de ${l.descripcion}`} value={p.precio} onChange={(e) => setPrecio(l, { precio: e.target.value })} /></td>
                    <td data-titulo="Dto. %" className="num"><input type="number" step="any" min={0} max={100} className="num" aria-label={`Descuento de ${l.descripcion}`} value={p.descuento} onChange={(e) => setPrecio(l, { descuento: e.target.value })} /></td>
                    <td data-titulo="Impuesto"><SelectorIva corto valor={p.codigoIva} opciones={deVenta} nombre={`Impuesto de ${l.descripcion}`} onCambio={(codigoIva) => setPrecio(l, { codigoIva })} /></td>
                  </>
                ) : (
                  <>
                    <td data-titulo="Precio" className="num">{l.precioUnitario === null ? <span className="mal">Sin precio</span> : eurPrecio(l.precioUnitario, 6)}</td>
                    <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>
                    <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
                  </>
                )}
                <td data-titulo="Base" className="num">{base === null ? "" : eur(base)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
  const t = a.totales;
  const totales = t && !cambiado && (
    <div className="totales-documento">
      <TotalDocumento etiqueta="Base imponible" valor={eur(t.base)} />
      {t.desglose.filter((d) => d.base !== 0 || t.desglose.length === 1).map((d) => <TotalDocumento key={`${d.codigoIva}`} etiqueta={`${nombreImpuesto([d.codigoIva])} ${cantidad(d.porcentaje)} %${t.desglose.length > 1 ? ` de ${eur(d.base)}` : ""}`} valor={eur(d.cuota)} />)}
      {t.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={eur(t.recargo)} />}
      <TotalDocumento etiqueta="Total" valor={eur(t.total)} fuerte />
    </div>
  );

  const transportista = transportistas.find((x) => x.id === form.transportistaId);
  const deLaFlota = {
    matriculas: (transportista?.vehiculos ?? []).filter((v) => v.activo).map((v) => v.matricula),
    conductores: (transportista?.conductores ?? []).filter((c) => c.activo).map((c) => c.nombre),
  };
  const envio = edita ? (
    <div className="rejilla">
      <Campo etiqueta="Dirección de envío" id="av_dir" ancho={6}><input id="av_dir" maxLength={300} value={form.direccionEnvio} onChange={(e) => set("direccionEnvio", e.target.value)} /></Campo>
      <Campo etiqueta="Transportista" id="av_transp" ancho={3}><SelectorMaestro id="av_transp" valor={form.transportistaId} opciones={transportistas} onCambio={(v) => set("transportistaId", v)} vacioTexto="Sin transportista" /></Campo>
      <Campo etiqueta="Portes" id="av_portes" ancho={3}>
        <select id="av_portes" value={form.portes} onChange={(e) => set("portes", e.target.value as CondicionPortes)}>{PORTES.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <Campo etiqueta="Matrícula" id="av_matricula" ancho={3}>
        <input id="av_matricula" maxLength={20} list="av_matriculas" value={form.matricula} onChange={(e) => set("matricula", e.target.value)} />
        <datalist id="av_matriculas">{deLaFlota.matriculas.map((m) => <option key={m} value={m} />)}</datalist>
      </Campo>
      <Campo etiqueta="Conductor" id="av_conductor" ancho={3}>
        <input id="av_conductor" maxLength={120} list="av_conductores" value={form.conductor} onChange={(e) => set("conductor", e.target.value)} />
        <datalist id="av_conductores">{deLaFlota.conductores.map((c) => <option key={c} value={c} />)}</datalist>
      </Campo>
      <Campo etiqueta="Sale el" id="av_salida"><input id="av_salida" type="date" value={form.fechaSalida} onChange={(e) => set("fechaSalida", e.target.value)} /></Campo>
      <Campo etiqueta="Llega el" id="av_llegada"><input id="av_llegada" type="date" value={form.fechaLlegada} onChange={(e) => set("fechaLlegada", e.target.value)} /></Campo>
      <Campo etiqueta="Incoterm" id="av_incoterm">
        <select id="av_incoterm" value={form.incoterm} onChange={(e) => set("incoterm", e.target.value)}>
          <option value="">Sin Incoterm</option>
          {INCOTERMS.map((i) => <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>)}
        </select>
      </Campo>
      <Campo etiqueta="Bultos" id="av_bultos"><input id="av_bultos" type="number" min={0} step={1} className="num" value={form.bultos} onChange={(e) => set("bultos", e.target.value)} /></Campo>
      <Campo etiqueta="Peso en kg" id="av_peso"><input id="av_peso" type="number" min={0} step="any" className="num" value={form.pesoKg} onChange={(e) => set("pesoKg", e.target.value)} /></Campo>
    </div>
  ) : lista([
    ["Dirección de envío", a.direccionEnvio], ["Transportista", a.transportistaId && <Enlace a={`/transportistas/${a.transportistaId}`}>{a.transportistaNombre ?? "Transportista"}</Enlace>],
    ["Portes", a.portes !== "NoAplica" && PORTES.find((p) => p.valor === a.portes)?.nombre], ["Matrícula", a.matricula], ["Conductor", a.conductor], ["Salió el", a.fechaSalida && fecha(a.fechaSalida)],
    ["Llegó el", a.fechaLlegada && fecha(a.fechaLlegada)], ["Incoterm", nombreIncoterm(a.incoterm)], ["Bultos", a.bultos], ["Peso", a.pesoKg && `${cantidad(a.pesoKg)} kg`],
  ]);

  return (
    <>
      <Ficha titulo={`Albarán ${a.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar}
        onGuardar={async () => { if (!edita) return; await guardar(); toast("Albarán guardado.", "ok"); }}
        principal={edita ? { texto: "Facturar", onHacer: facturar } : undefined}
        subtitulo={<><span>{a.clienteNombre}</span><span>· {fecha(a.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {puede && a.estado !== "Anulado" && a.lineas.every((l) => l.cantidadFacturada === 0) && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin factura</button>}
            {puede && a.estado === "SinFactura" && <button type="button" className="btn small terciario" onClick={() => void reabrir()}>Volver a abrir</button>}
            {a.estado !== "Anulado" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>Enviar</button>}
            <button type="button" className="btn small terciario" onClick={() => void imprimir(!conPrecios)}>{conPrecios ? "Imprimir sin precios" : "Imprimir con precios"}</button>
            <button type="button" className="btn small secondary" onClick={() => void imprimir(conPrecios)}>Imprimir</button>
          </>
        }
        pestanas={[
          {
            id: "albaran", titulo: "Albarán",
            contenido: (
              <>
                {a.estado === "Anulado" && <p className="aviso error" role="note">Anulado el {fechaHora(a.cerradoEn)}: {a.motivoCierre}. La mercancía volvió al almacén.</p>}
                {a.estado === "SinFactura" && <p className="aviso" role="note">Cerrado sin factura el {fechaHora(a.cerradoEn)}: {a.motivoCierre}.</p>}
                {sinPrecio > 0 && abierto(a.estado) && <p className="aviso" role="note">{sinPrecio === 1 ? "Hay una línea sin precio" : `Hay ${sinPrecio} líneas sin precio`}: hasta ponerlo no se puede facturar.</p>}
                {lista([...suyos, ...(edita ? [] : [["Referencia", a.referencia], ["Comercial", a.comercialNombre], ["Centro de coste", centro && textoCentro(centro)]] as [string, ReactNode][])])}
                {edita && (
                  <div className="rejilla">
                    <Campo etiqueta="Referencia" id="av_ref"><input id="av_ref" maxLength={100} value={form.referencia} onChange={(e) => set("referencia", e.target.value)} /></Campo>
                    <Campo etiqueta="Comercial" id="av_comercial"><SelectorMaestro id="av_comercial" valor={form.comercialId} opciones={comerciales} onCambio={(v) => set("comercialId", v)} vacioTexto="Sin comercial" /></Campo>
                    {(centros.length > 0 || form.centroCosteId) && (
                      <Campo etiqueta="Centro de coste" id="av_centro"><SelectorCentroCoste id="av_centro" centros={centros} valor={form.centroCosteId} onCambio={(v) => set("centroCosteId", v)} vacio="El de cada artículo" /></Campo>
                    )}
                  </div>
                )}
                <h3 className="seccion-ficha">Lo que se entregó</h3>
                {lineas}
                {totales}
                {a.mencionPlastico && <p className="mencion-documento">{a.mencionPlastico}</p>}
              </>
            ),
          },
          {
            id: "envio", titulo: "Envío",
            contenido: (
              <>
                {envio}
                {a.cartas.length > 0 ? lista([[a.cartas.length === 1 ? "Carta de porte" : "Cartas de porte", <DocumentosEnlazados documentos={a.cartas.map((c) => ({ id: c.id, numero: c.numeroCompleto }))} base="/cartas-porte" />]])
                  : a.estado !== "Anulado" && puede && ir && <p><button type="button" className="btn small secondary" onClick={() => ir(`/cartas-porte/nuevo?albaran=${a.id}`)}>Hacer su carta de porte</button></p>}
              </>
            ),
          },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? (
              <div className="rejilla">
                <Campo etiqueta="Observaciones que salen en el albarán y en su factura" id="av_obs" ancho={6}><textarea id="av_obs" rows={5} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} /></Campo>
                <Campo etiqueta="Notas internas" id="av_notas" ancho={6}><textarea id="av_notas" rows={5} value={form.notasInternas} onChange={(e) => set("notasInternas", e.target.value)} /></Campo>
              </div>
            ) : a.observaciones || a.notasInternas ? (
              <>
                {a.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{a.observaciones}</p></>}
                {a.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{a.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
        ]} />
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${a.numeroCompleto}`} textoAceptar="Anular" onAceptar={hacer("anular", "Albarán anulado.")} onCancelar={() => setDialogo(null)}>
          La mercancía vuelve a su almacén y a su lote{a.pedidos.length > 0 && ", y el pedido vuelve a tenerla por servir"}. El albarán conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${a.numeroCompleto} sin factura`} textoAceptar="Cerrar sin factura" onAceptar={hacer("cerrar", "Albarán cerrado sin factura.")} onCancelar={() => setDialogo(null)}>
          Lo que queda por facturar no se cobrará: una muestra, una reposición o un regalo. Se puede volver a abrir.
        </DialogoMotivo>
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`el albarán ${a.numeroCompleto}`} ruta={`/albaranes-venta/${a.id}`} onCerrar={() => setDialogo(null)} />}
      {dialogo === "facturar" && (
        <FacturarAlbaranes albaranes={[a]} riesgo={riesgo} onCerrar={() => setDialogo(null)}
          onHecha={(f) => { setDialogo(null); toast(`Factura ${f.numeroCompleto} emitida: ${eur(f.total)}.`, "ok"); onCambio(); }} />
      )}
      {riesgo.dialogo}
    </>
  );
}

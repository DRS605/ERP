import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { nombreDocumento, textoFirma } from "../lib/documentosCompra";
import {
  DOCUMENTOS_FILTRO_COMPRA, filtrosDeFacturasCompra, filtrosFacturasCompraApi, SITUACIONES_FILTRO_COMPRA, situacionDeFacturaCompra, type FacturaCompraEnLista, type FiltrosFacturasCompra, type ListaFacturasCompra,
} from "../lib/facturasCompra";
import { eur, fecha } from "../lib/format";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaFacturaCompra } from "./FichaFacturaCompra";
import { NuevaFacturaCompra } from "./NuevaFacturaCompra";

/** Las facturas de compra y los gastos: de quién son, qué falta por pagar y cuándo vence. Cada una se abre a página completa (/facturas-compra/{id}). */
export function FacturasCompra() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaFacturasCompra | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosFacturasCompra>(() => filtrosDeFacturasCompra(inicial));
  const puede = sesion.tienePermiso("gasto.gestionar");

  const consulta = consultaDe(filtrosFacturasCompraApi(filtros));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaFacturasCompra>(`/compras/facturas${consulta}`)
      .then((l) => { if (vigente) { setLista({ facturas: l?.facturas ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const facturas = useMemo(() => lista?.facturas ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && facturas, {
    // La ficha lee la factura entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });
  const poner = (cambio: Partial<FiltrosFacturasCompra>) => setFiltros((f) => ({ ...f, ...cambio }));

  const columnas = useMemo<Columna<FacturaCompraEnLista>[]>(() => {
    const anulada = (f: FacturaCompraEnLista) => f.situacion === "Anulada";
    return [
      { clave: "fecha", titulo: "Fecha", valor: (f) => f.fechaFactura, render: (f) => fecha(f.fechaFactura) },
      { clave: "numero", titulo: "Registro", valor: (f) => f.numero, render: (f) => <strong className="mono entero">{f.numero}</strong> },
      { clave: "registro", titulo: "Fecha de registro", soloExportar: true, valor: (f) => f.fecha, render: () => null },
      {
        clave: "factura", titulo: "Nº de factura", valor: (f) => f.numeroProveedor ?? "",
        render: (f) => (
          <>
            {f.numeroProveedor && <span className="mono entero">{f.numeroProveedor}</span>}
            {f.documentoExpedido && <span className="dato-menor">{nombreDocumento(f.documentoExpedido, f.rectificativa)}{!f.firmadoEn && !anulada(f) && `. ${textoFirma(f.documentoExpedido, null)}`}</span>}
            {f.dua ? <span className="dato-menor">Declaración de importación</span> : f.rectificativa && !f.documentoExpedido && <span className="dato-menor">Rectificativa</span>}
          </>
        ),
      },
      { clave: "proveedor", titulo: "Proveedor", minimo: 150, valor: (f) => f.proveedor ?? "", render: (f) => f.proveedor },
      { clave: "nif", titulo: "NIF", soloExportar: true, valor: (f) => f.proveedorNif ?? "", render: () => null },
      { clave: "concepto", titulo: "Concepto", minimo: 160, valor: (f) => f.concepto,
        render: (f) => <><span className="una-linea" title={f.concepto}>{f.concepto}</span>{f.adjuntos > 0 && <div className="dato-menor">{f.adjuntos === 1 ? "1 adjunto" : `${f.adjuntos} adjuntos`}</div>}</> },
      { clave: "documentos", titulo: "Albaranes y pedidos", soloExportar: true, valor: (f) => f.documentos.join(", "), render: () => null },
      {
        clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (f) => situacionDeFacturaCompra(f).nombre,
        render: (f) => { const s = situacionDeFacturaCompra(f); return <span className={`pill ${s.clase}`}>{s.nombre}</span>; },
      },
      { clave: "vencimiento", titulo: "Vencimiento", valor: (f) => f.vencimiento ?? "", render: (f) => f.vencimiento && f.pendiente > 0 && fecha(f.vencimiento) },
      { clave: "adjuntos", titulo: "Adjuntos", numerica: true, soloExportar: true, valor: (f) => f.adjuntos, render: () => null },
      // Lo anulado no suma.
      { clave: "base", titulo: "Base", numerica: true, soloExportar: true, valor: (f) => (anulada(f) ? 0 : f.base), render: () => null },
      { clave: "total", titulo: "Total", numerica: true, valor: (f) => (anulada(f) ? 0 : f.total), suma: (t) => eur(t), render: (f) => (anulada(f) ? <s className="muted">{eur(f.total)}</s> : <>{eur(f.total)}<EnSuMoneda divisa={f.divisa} importe={f.totalDivisa} /></>) },
      { clave: "pendiente", titulo: "Pendiente", numerica: true, valor: (f) => (anulada(f) ? 0 : f.pendiente), suma: (t) => eur(t), render: (f) => (!anulada(f) && f.pendiente !== 0 ? <strong>{eur(f.pendiente)}</strong> : "") },
    ];
  }, [facturas]);
  const tabla = useTabla(columnas, facturas);
  const deUnProveedor = filtros.proveedorId && facturas[0]?.proveedor;

  return (
    <>
      <RutaFicha base="/facturas-compra" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaFacturaCompra key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaFacturaCompra key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar}
            onHecho={(f) => { toast(f.estado === "PendienteAprobacion" ? `Factura ${f.numeroCompleto} registrada, pendiente de aprobación.` : `Factura ${f.numeroCompleto} registrada.`, "ok"); cargar(); abrir({ id: f.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Facturas de compra</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva factura</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar facturas" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
              <option value="">Todas las situaciones</option>
              {SITUACIONES_FILTRO_COMPRA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <select aria-label="Documento" value={filtros.documento} onChange={(e) => poner({ documento: e.target.value })}>
              <option value="">Todos los documentos</option>
              {DOCUMENTOS_FILTRO_COMPRA.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            {filtros.proveedorId && <button type="button" className="btn small ghost" onClick={() => poner({ proveedorId: "" })}>{deUnProveedor || "Proveedor"} ✕</button>}
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["factura", "facturas"]} exportarComo="facturas-compra" claveFila={(f) => f.id} onFila={(f) => (f.dua && ir ? ir(`/importaciones/${f.id}`) : abrir(f))} vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "No hay facturas de compra."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}

import { Fragment, type ReactNode } from "react";
import type { CargoVenta, DatosCargo, TotalesVenta } from "../lib/cargosVenta";
import { cantidad, fecha } from "../lib/format";
import { etiquetaCorta, nombreImpuesto } from "../lib/impuestos";
import { useDinero } from "../lib/moneda";
import { EnEuros } from "./CampoDivisa";
import { EnLaFactura, FilasAparte, FilasConceptos, FilasSuplidos, puestosEnLinea, ResumenCargos } from "./CargosDocumento";
import { DescripcionLinea, type KitDeLinea } from "./DescripcionLinea";
import { TotalDocumento } from "./TotalDocumento";
import { Enlace } from "./Enlace";

/** Los datos de un documento que ya no se cambia, cada uno con su nombre. Lo que no tiene no sale. */
export function DatosDocumento({ datos }: { datos: [string, ReactNode][] }) {
  return <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>;
}

interface LineaLeida {
  id: string;
  productoId?: string | null;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento?: number;
  codigoIva: string;
  base: number;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
}

/** Las líneas de un documento de venta que ya no se cambia. */
export function LineasLeidas<L extends LineaLeida>({ titulo, lineas, cargos, totales, avance = [], nota }: {
  titulo: string;
  lineas: L[];
  /** Los conceptos adicionales del documento: los de una línea salen debajo de ella. */
  cargos?: CargoVenta[];
  totales?: TotalesVenta | null;
  /** Lo que se ha hecho ya con cada una: servido, facturado… */
  avance?: { titulo: string; valor: (l: L) => number | undefined }[];
  nota?: (l: L) => ReactNode;
}) {
  const { dinero, unitario } = useDinero();
  const tipoDe = (codigo: string) => {
    const d = totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta({ codigo, porcentaje: d.porcentaje }) : codigo;
  };
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label={titulo}>
        <thead>
          <tr>
            <th>Artículo</th><th className="num">Cantidad</th>{avance.map((a) => <th key={a.titulo} className="num">{a.titulo}</th>)}<th className="num">Precio</th><th className="num">Dto. %</th>
            <th>{nombreImpuesto(lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th>
          </tr>
        </thead>
        <tbody>
          {lineas.map((l) => (
            <Fragment key={l.id}>
              <tr>
                <td data-titulo="Artículo"><div><DescripcionLinea linea={l} a={l.productoId ? `/productos/${l.productoId}` : null} />{nota?.(l)}</div></td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                {avance.map((a) => { const v = a.valor(l); return <td key={a.titulo} data-titulo={a.titulo} className="num">{v ? cantidad(v) : ""}</td>; })}
                <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, 6)}</td>
                <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>
                <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
                <td data-titulo="Base" className="num">{dinero(l.base)}</td>
              </tr>
              <FilasConceptos conceptos={puestosEnLinea(cargos, l.id, tipoDe)} columnas={6 + avance.length} />
            </Fragment>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Lo que suma un documento de venta que ya no se cambia, con su IVA por tipos, y lo que dicen sus cargos y abonos. */
export function TotalesLeidos({ totales: t, lineas, cargos, enLaFactura }: { totales: TotalesVenta | null | undefined; lineas: { base: number }[]; cargos?: CargoVenta[]; enLaFactura: DatosCargo[] }) {
  const { dinero } = useDinero();
  return !t ? null : (
    <>
      <div className="totales-documento">
        <FilasAparte cargos={cargos} neto={lineas.reduce((suma, l) => suma + l.base, 0)} />
        <TotalDocumento etiqueta="Base imponible" valor={dinero(t.base)} />
        {t.desglose.filter((d) => d.base !== 0 || t.desglose.length === 1).map((d) => <TotalDocumento key={d.codigoIva} etiqueta={`${nombreImpuesto([d.codigoIva])} ${cantidad(d.porcentaje)} %${t.desglose.length > 1 ? ` de ${dinero(d.base)}` : ""}`} valor={dinero(d.cuota)} />)}
        {t.recargo !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(t.recargo)} />}
        <FilasSuplidos cargos={cargos} />
        <TotalDocumento etiqueta="Total" valor={dinero(t.total)} fuerte />
      </div>
      <EnEuros total={t.total} />
      <ResumenCargos cargos={cargos} />
      <EnLaFactura cargos={enLaFactura} />
    </>
  );
}

/** Cuántos de los que tiene en curso se enumeran. */
const A_LA_VISTA = 5;

/** Lo que el cliente ya tiene en curso, para no hacerlo dos veces. */
export function EnCurso<D extends { id: string; numeroCompleto: string; referencia: string | null; fecha: string }>({ uno, varios, ruta, documentos, detalle }: {
  /** «Ya tiene un pedido por entregar» */
  uno: string;
  /** Lo que va detrás de cuántos: «pedidos por entregar». */
  varios: string;
  ruta: string;
  documentos: D[];
  detalle: (d: D) => string;
}) {
  return documentos.length === 0 ? null : (
    <div className="aviso aviso-lista" role="note">
      {documentos.length === 1 ? `${uno}:` : `${documentos.length} ${varios}:`}
      <ul>
        {documentos.slice(0, A_LA_VISTA).map((d) => (
          <li key={d.id}><Enlace a={`${ruta}/${d.id}`} className="mono">{d.numeroCompleto}</Enlace>{d.referencia && ` (${d.referencia})`} del {fecha(d.fecha)}{detalle(d)}</li>
        ))}
        {documentos.length > A_LA_VISTA && <li>y {documentos.length - A_LA_VISTA} más</li>}
      </ul>
    </div>
  );
}

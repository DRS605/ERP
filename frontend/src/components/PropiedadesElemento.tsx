import { camposPara, porGrupos, useContextoDiseno } from "../lib/contextoDiseno";
import { NOMBRES_TABLA, textoLegible, type Alineacion, type ColumnaTabla, type DatoDiseno, type Elemento, type EstiloDiseno, type FormatoValor, type TipoElemento } from "../lib/disenosImpresos";
import { CampoCasilla, CampoColor, CampoEleccion, CampoMedida } from "./ControlesDiseno";
import { CampoFormula } from "./EditorFormula";
import { ListaEditable } from "./ListaEditable";

const ALINEACIONES: readonly (readonly [Alineacion, string])[] = [["Izquierda", "Izquierda"], ["Centro", "Centro"], ["Derecha", "Derecha"], ["Justificado", "Justificado"]];
const FORMATOS: readonly (readonly [FormatoValor | "", string])[] = [
  ["", "Según campo"], ["Importe", "Importe con moneda"], ["Decimales", "Dos decimales"], ["Precio", "Precio"], ["Cantidad", "Cantidad"], ["Entero", "Entero"], ["Numero", "Número"], ["Porcentaje", "Porcentaje"], ["Fecha", "Fecha"],
];
/** Los que no escriben nada: sin letra ni alineación. */
const SIN_LETRA: TipoElemento[] = ["Raya", "Espacio", "SaltoPagina", "Imagen", "QrTributario"];
const SIN_ALINEACION: TipoElemento[] = ["Raya", "Espacio", "SaltoPagina", "Tabla", "Datos", "Impuestos", "Totales", "Cliente", "QrTributario", "Avisos", "Menciones", "Contravalor", "Firma"];
const CON_ROTULO: TipoElemento[] = ["Texto", "Codigo", "Tabla", "Vencimientos", "CuentaCobro"];

const NUMEROS: FormatoValor[] = ["Numero", "Importe", "Precio", "Cantidad", "Porcentaje", "Entero", "Decimales"];
const SUMABLES: FormatoValor[] = ["Importe", "Cantidad", "Decimales", "Entero"];

/** Todo lo que se puede decir de un elemento, según de qué clase es. */
export function PropiedadesElemento({ elemento: e, onCambio }: { elemento: Elemento; onCambio: (cambio: Partial<Elemento>, campo: string) => void }) {
  const { definicion, imagenes, elegirImagen, soloLectura } = useContextoDiseno();
  const estilo = e.estilo ?? {};
  const p = `el_${e.id}`;
  const conEstilo = (cambio: Partial<EstiloDiseno>) => onCambio({ estilo: { ...estilo, ...cambio } }, `estilo.${Object.keys(cambio)[0]}`);
  const opcionesDe = (tabla: string | null, prefijo: string) => porGrupos(camposPara(definicion, tabla), (c) => c.grupo).map(([titulo, suyos]) => ({ titulo, opciones: suyos.map((c) => ({ valor: `${prefijo}${c.campo.clave}`, nombre: c.campo.nombre })) }));
  const campo = (clave: string) => definicion.campos.find((c) => c.campo.clave === clave)?.campo;

  const datoNuevo = (valor: string): DatoDiseno => ({ rotulo: valor ? campo(valor.slice(1))?.nombre ?? "" : "", valor: valor === "·" ? "" : `{${valor.slice(1)}}` });
  const columnaNueva = (valor: string): ColumnaTabla => {
    const c = valor === "·" ? undefined : campo(valor.slice(1));
    const numero = !!c && NUMEROS.includes(c.formato);
    return { titulo: c?.nombre ?? "", valor: c ? `{${c.clave}}` : "", ancho: c?.formato === "Texto" || !c ? null : 70, alineacion: numero ? "Derecha" : "Izquierda", suma: false };
  };
  const VACIA = { titulo: "Contenido propio", opciones: [{ valor: "·", nombre: "Texto o fórmula" }] };
  const origen = e.origen ?? "Linea";
  const imagen = imagenes.find((i) => i.id === e.imagenId);

  return (
    <div className="propiedades">
      {(e.tipo === "Texto" || e.tipo === "Codigo" || e.tipo === "Firma") && (
        <div className="rejilla"><CampoFormula etiqueta={e.tipo === "Codigo" ? "Dato del código" : "Texto"} id={`${p}_texto`} valor={e.texto} lineas={e.tipo === "Texto" ? 4 : 1} onCambio={(v) => onCambio({ texto: v }, "texto")} /></div>
      )}
      {e.tipo === "Codigo" && (
        <div className="rejilla"><CampoEleccion etiqueta="Código" id={`${p}_codigo`} ancho={6} valor={e.codigo ?? "Qr"} opciones={[["Qr", "QR"], ["Code128", "Code 128"], ["Ean13", "EAN-13"]]} onCambio={(v) => onCambio({ codigo: v }, "codigo")} /></div>
      )}
      {e.tipo === "Imagen" && (
        <div className="campo imagen-elegida">
          <span className="etiqueta-grupo">Contenido</span>
          <div className="campo-con-boton">
            <span>{e.imagenId ? imagen?.nombre ?? "Imagen eliminada" : "Logotipo de la empresa"}</span>
            {!soloLectura && <button type="button" className="btn small secondary" onClick={() => elegirImagen((id) => onCambio({ imagenId: id }, "imagenId"))}>Cambiar</button>}
          </div>
        </div>
      )}
      {e.tipo === "Emisor" && (
        <div className="grupo-casillas">
          <CampoCasilla etiqueta="Logotipo" valor={e.conLogo ?? true} onCambio={(v) => onCambio({ conLogo: v }, "conLogo")} />
          <CampoCasilla etiqueta="Teléfono, web y correo electrónico" valor={e.conContacto ?? true} onCambio={(v) => onCambio({ conContacto: v }, "conContacto")} />
        </div>
      )}
      {e.tipo === "Cliente" && <div className="grupo-casillas"><CampoCasilla etiqueta="Dirección de envío y destinatario de la factura" valor={e.conEntrega ?? true} onCambio={(v) => onCambio({ conEntrega: v }, "conEntrega")} /></div>}
      {e.tipo === "Raya" && (
        <div className="rejilla">
          <CampoMedida etiqueta="Grosor, en puntos" id={`${p}_grosor`} valor={e.grosor ?? 0.75} porDefecto={0.75} onCambio={(v) => onCambio({ grosor: v ?? 0.75 }, "grosor")} />
          <CampoColor etiqueta="Color" id={`${p}_color`} vacio="Gris claro" valor={estilo.color} onCambio={(v) => conEstilo({ color: v })} />
        </div>
      )}

      {e.tipo === "Datos" && (
        <>
          <div className="rejilla">
            <CampoEleccion etiqueta="Disposición" id={`${p}_disposicion`} valor={e.disposicion ?? "Recuadro"} opciones={[["Recuadro", "En columnas"], ["Renglones", "En renglones"], ["Sumas", "Valor a la derecha"]]} onCambio={(v) => onCambio({ disposicion: v }, "disposicion")} />
            {(e.disposicion ?? "Recuadro") === "Recuadro" && <CampoEleccion etiqueta="Datos por fila" id={`${p}_porfila`} valor={String(e.porFila ?? 4)} opciones={["1", "2", "3", "4", "5", "6"].map((n) => [n, n] as const)} onCambio={(v) => onCambio({ porFila: Number(v) }, "porFila")} />}
          </div>
          <ListaEditable titulo="Datos" lista={e.datos ?? []} nombre={(d) => textoLegible(d.rotulo || d.valor, definicion)} onCambio={(datos) => onCambio({ datos }, "datos")} textoAnadir="Añadir dato" anadir={[VACIA, ...opcionesDe(null, "=")]} onAnadir={datoNuevo}
            editor={(d, cambiar, i) => (
              <>
                <CampoFormula etiqueta="Rótulo" id={`${p}_d${i}_rotulo`} valor={d.rotulo} onCambio={(v) => cambiar({ rotulo: v ?? "" })} />
                <CampoFormula etiqueta="Valor" id={`${p}_d${i}_valor`} valor={d.valor} onCambio={(v) => cambiar({ valor: v ?? "" })} />
                <CampoFormula etiqueta="Condición" id={`${p}_d${i}_condicion`} esCondicion valor={d.condicion} onCambio={(v) => cambiar({ condicion: v })} />
              </>
            )} />
        </>
      )}

      {e.tipo === "Tabla" && (
        <>
          <div className="rejilla">
            <CampoEleccion etiqueta="Contenido" id={`${p}_origen`} valor={origen} opciones={definicion.tablas.map((t) => [t, NOMBRES_TABLA[t] ?? t] as const)}
              onCambio={(v) => onCambio({ origen: v, grupo: null, filtro: null, subtotales: false, reunirGrupos: false, columnas: camposPara(definicion, v).filter((c) => c.campo.fila === v).slice(0, 4).map((c) => columnaNueva(`=${c.campo.clave}`)) }, "origen")} />
            <CampoEleccion etiqueta="Rayado" id={`${p}_rayado`} valor={e.rayado ?? "Rayas"} opciones={[["Rayas", "Líneas entre filas"], ["Alterno", "Filas alternas"], ["Rejilla", "Cuadrícula"], ["Ninguno", "Sin rayado"]]} onCambio={(v) => onCambio({ rayado: v }, "rayado")} />
          </div>
          <ListaEditable titulo="Columnas" lista={e.columnas ?? []} nombre={(c) => textoLegible(c.titulo || c.valor, definicion)} onCambio={(columnas) => onCambio({ columnas }, "columnas")} textoAnadir="Añadir columna" anadir={[VACIA, ...opcionesDe(origen, "=")]} onAnadir={columnaNueva}
            editor={(c, cambiar, i) => {
              const unica = /^\{([\p{L}\p{N}_.]+)\}$/u.exec(c.valor.trim());
              const sumable = !unica || !campo(unica[1]) || SUMABLES.includes(campo(unica[1])!.formato);
              return (
                <>
                  <CampoFormula etiqueta="Título" id={`${p}_c${i}_titulo`} valor={c.titulo} onCambio={(v) => cambiar({ titulo: v ?? "" })} />
                  <CampoFormula etiqueta="Valor" id={`${p}_c${i}_valor`} tabla={origen} valor={c.valor} onCambio={(v) => cambiar({ valor: v ?? "" })} />
                  <CampoFormula etiqueta="Detalle bajo el valor" id={`${p}_c${i}_detalle`} tabla={origen} lineas={3} valor={c.detalle} onCambio={(v) => cambiar({ detalle: v })} />
                  <CampoMedida etiqueta="Ancho, en puntos" id={`${p}_c${i}_ancho`} valor={c.ancho} onCambio={(v) => cambiar({ ancho: v })} />
                  <CampoEleccion etiqueta="Alineación" id={`${p}_c${i}_alineacion`} valor={c.alineacion ?? "Izquierda"} opciones={ALINEACIONES} onCambio={(v) => cambiar({ alineacion: v })} />
                  <CampoEleccion etiqueta="Formato" id={`${p}_c${i}_formato`} ancho={6} valor={c.formato ?? ""} opciones={FORMATOS} onCambio={(v) => cambiar({ formato: v || null })} />
                  <CampoFormula etiqueta="Condición" id={`${p}_c${i}_condicion`} esCondicion valor={c.condicion} onCambio={(v) => cambiar({ condicion: v })} />
                  <div className="campo ancho-6 grupo-casillas">
                    <CampoCasilla etiqueta="Negrita" valor={!!c.negrita} onCambio={(v) => cambiar({ negrita: v })} />
                    {(sumable || c.suma) && <CampoCasilla etiqueta="Total al final de la tabla" valor={!!c.suma} onCambio={(v) => cambiar({ suma: v })} />}
                  </div>
                </>
              );
            }} />
          <h3 className="seccion-ficha">Filas</h3>
          <div className="rejilla">
            <CampoFormula etiqueta="Agrupar por" id={`${p}_grupo`} tabla={origen} valor={e.grupo} onCambio={(v) => onCambio({ grupo: v }, "grupo")} />
            <CampoFormula etiqueta="Filtro" id={`${p}_filtro`} tabla={origen} esCondicion valor={e.filtro} onCambio={(v) => onCambio({ filtro: v }, "filtro")} />
          </div>
          <div className="grupo-casillas">
            <CampoCasilla etiqueta="Títulos de las columnas" valor={e.conTitulos ?? true} onCambio={(v) => onCambio({ conTitulos: v }, "conTitulos")} />
            {e.grupo && <CampoCasilla etiqueta="Reunir las filas de cada grupo" valor={!!e.reunirGrupos} onCambio={(v) => onCambio({ reunirGrupos: v }, "reunirGrupos")} />}
            {e.grupo && <CampoCasilla etiqueta="Subtotal de cada grupo" valor={!!e.subtotales} onCambio={(v) => onCambio({ subtotales: v }, "subtotales")} />}
          </div>
        </>
      )}

      {(e.tipo === "Imagen" || e.tipo === "Codigo" || e.tipo === "Espacio" || e.tipo === "Firma") && (
        <div className="rejilla">
          <CampoMedida etiqueta="Alto, en mm" id={`${p}_alto`} valor={e.alto} onCambio={(v) => onCambio({ alto: v }, "alto")} />
          {(e.tipo === "Imagen" || e.tipo === "Codigo") && <CampoMedida etiqueta="Ancho, en mm" id={`${p}_ancho`} valor={e.ancho} onCambio={(v) => onCambio({ ancho: v }, "ancho")} />}
        </div>
      )}
      {CON_ROTULO.includes(e.tipo) && <div className="rejilla"><CampoFormula etiqueta="Rótulo superior" id={`${p}_rotulo`} valor={e.rotulo} onCambio={(v) => onCambio({ rotulo: v }, "rotulo")} /></div>}

      {!SIN_LETRA.includes(e.tipo) || !SIN_ALINEACION.includes(e.tipo) ? <h3 className="seccion-ficha">Aspecto</h3> : null}
      <div className="rejilla">
        {!SIN_ALINEACION.includes(e.tipo) && <CampoEleccion etiqueta="Alineación" id={`${p}_alineacion`} valor={estilo.alineacion ?? "Izquierda"} opciones={ALINEACIONES} onCambio={(v) => conEstilo({ alineacion: v })} />}
        {!SIN_LETRA.includes(e.tipo) && (
          <>
            <CampoMedida etiqueta="Letra, en puntos" id={`${p}_letra`} valor={estilo.letra} onCambio={(v) => conEstilo({ letra: v })} />
            <CampoColor etiqueta="Color" id={`${p}_tono`} vacio="Según documento" valor={estilo.color} onCambio={(v) => conEstilo({ color: v })} />
          </>
        )}
        {e.tipo !== "SaltoPagina" && e.tipo !== "Espacio" && e.tipo !== "Raya" && (
          <>
            <CampoColor etiqueta="Fondo" id={`${p}_fondo`} vacio="Sin fondo" valor={estilo.fondo} onCambio={(v) => conEstilo({ fondo: v })} />
            <CampoMedida etiqueta="Borde, en puntos" id={`${p}_borde`} valor={estilo.borde || null} porDefecto={0} onCambio={(v) => conEstilo({ borde: v ?? 0 })} />
            {!!estilo.borde && <CampoColor etiqueta="Color del borde" id={`${p}_colorborde`} vacio="Gris claro" valor={estilo.colorBorde} onCambio={(v) => conEstilo({ colorBorde: v })} />}
            <CampoMedida etiqueta="Relleno, en puntos" id={`${p}_relleno`} valor={estilo.relleno || null} porDefecto={0} onCambio={(v) => conEstilo({ relleno: v ?? 0 })} />
          </>
        )}
      </div>
      {!SIN_LETRA.includes(e.tipo) && (
        <div className="grupo-casillas en-linea">
          <CampoCasilla etiqueta="Negrita" valor={!!estilo.negrita} onCambio={(v) => conEstilo({ negrita: v })} />
          <CampoCasilla etiqueta="Cursiva" valor={!!estilo.cursiva} onCambio={(v) => conEstilo({ cursiva: v })} />
        </div>
      )}

      <h3 className="seccion-ficha">Impresión</h3>
      <div className="rejilla"><CampoFormula etiqueta="Condición" id={`${p}_condicion`} esCondicion valor={e.condicion} onCambio={(v) => onCambio({ condicion: v }, "condicion")} /></div>
    </div>
  );
}

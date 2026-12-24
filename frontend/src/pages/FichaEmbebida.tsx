// Ficha de cliente, de proveedor, de comercial, de forma de pago, de zona de reparto, de transportista, de tipo de cliente/proveedor,
// de carta de porte, de agricultor, de artículo, de familia de artículos, de unidad de medida o de tarifa de venta sola, sin la lista ni el menú: /ficha/cliente/{id|nuevo}, /ficha/proveedor/{id|nuevo}[?acreedor=1],
// /ficha/comercial/{id|nuevo}, /ficha/forma-pago/{id|nuevo}, /ficha/zona-reparto/{id|nuevo}, /ficha/transportista/{id|nuevo},
// /ficha/tipo-tercero/{id|nuevo}, /ficha/agricultor/{id|nuevo}, /ficha/unidad-medida/{id|nuevo}, /ficha/mercancia/{id|nuevo}, /ficha/tarifa/{id|nuevo}, /ficha/cargo-defecto/{id|nuevo}, /ficha/serie/{id|nuevo}, /ficha/factura-periodica/{id|nuevo}, /ficha/familia/{id|nuevo}[?padre={id}], /ficha/carta-porte/{id|nuevo}[?albaran={id}&factura={id}, las veces que haga falta] y /ficha/articulo/{id|nuevo}[?copia={id}],
// con ?pestana=… para abrirla en una pestaña. La abre la interfaz clásica en un marco a pantalla completa
// (sus fichas antiguas se han retirado) y se le avisa al cerrar o guardar. Abierta directamente en el
// navegador, al terminar vuelve a la lista.
import { useEffect, useState } from "react";
import { Navigate, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { useAuth } from "../lib/auth";
import { useToast } from "../lib/toast";
import { avisarMarco, dentroDeMarco, type AccionFicha } from "../lib/marco";
import type { Cliente, Proveedor } from "../lib/tipos";
import type { FormaPago } from "../lib/formasPago";
import { FichaCliente } from "./FichaCliente";
import { FichaProveedor } from "./FichaProveedor";
import { FichaFormaPago } from "./FichaFormaPago";
import { FichaComercial } from "./FichaComercial";
import type { Comercial } from "../lib/comerciales";
import { FichaZona } from "./FichaZona";
import type { Zona } from "../lib/zonas";
import { FichaTransportista } from "./FichaTransportista";
import type { Transportista } from "../lib/transportistas";
import { FichaCartaPorte } from "./FichaCartaPorte";
import { documentosDeConsulta } from "../lib/cartasPorte";
import { FichaTipoTercero } from "./FichaTipoTercero";
import type { TipoTercero } from "../lib/tiposTercero";
import { FichaEntidadBancaria } from "./FichaEntidadBancaria";
import type { EntidadBancaria } from "../lib/entidadesBancarias";
import { FichaAgricultor } from "./FichaAgricultor";
import type { Agricultor } from "../lib/agricultores";
import { siguienteCodigo } from "./FormasPago";
import { FichaArticulo } from "./FichaArticulo";
import type { Articulo } from "../lib/articulos";
import { FichaUnidadMedida } from "./FichaUnidadMedida";
import type { UnidadMedida } from "../lib/unidades";
import { FichaMarca } from "./FichaMarca";
import { FichaFabricante } from "./FichaFabricante";
import type { Fabricante, Marca } from "../lib/marcas";
import { FichaMercancia } from "./FichaMercancia";
import { FichaPeligrosa } from "./FichaPeligrosa";
import type { MercanciaPeligrosa } from "../lib/peligrosas";
import type { CodigoMercancia } from "../lib/mercancias";
import { FichaFamilia } from "./FichaFamilia";
import type { Familia } from "../lib/familias";
import { FichaCaracteristica } from "./FichaCaracteristica";
import type { Caracteristica } from "../lib/caracteristicas";
import { FichaCargoDefecto } from "./FichaCargoDefecto";
import type { CargoDefecto } from "../lib/cargosDefecto";
import { FichaSerie } from "./FichaSerie";
import type { FichaDeSerie } from "../lib/series";
import { FichaTarifa } from "./FichaTarifa";
import { FichaFacturaPeriodica } from "./FichaFacturaPeriodica";
import { Mostrador } from "./Mostrador";
import type { Tarifa } from "../lib/tarifas";

const RUTAS: Record<string, string> = {
  cliente: "/clientes", proveedor: "/proveedores", "forma-pago": "/formas-pago", comercial: "/comerciales", "zona-reparto": "/zonas-reparto",
  transportista: "/transportistas", "carta-porte": "/cartas-porte", "tipo-tercero": "/tipos-tercero", agricultor: "/agricultores",
  "entidad-bancaria": "/entidades-bancarias", articulo: "/productos",
  "unidad-medida": "/unidades-medida", marca: "/marcas", fabricante: "/fabricantes", mercancia: "/codigos-mercancia", peligrosa: "/mercancias-peligrosas", familia: "/familias", caracteristica: "/caracteristicas", tarifa: "/tarifas",
  "cargo-defecto": "/cargos-abonos", "factura-periodica": "/facturas-recurrentes", serie: "/series", tpv: "/inicio",
};
/** Las que leen por sí mismas lo que necesitan. */
const PERIODICA = "factura-periodica";
/** El puesto de venta, sin menú: /ficha/tpv/nuevo. */
const MOSTRADOR = "tpv";
/** Las que no se leen de la misma dirección que su lista. */
const LECTURAS: Record<string, string> = { "cargo-defecto": "/parametros/cargos-defecto" };

export function FichaEmbebida() {
  const { entidad = "", id = "" } = useParams();
  const [consulta] = useSearchParams();
  const navegar = useNavigate();
  const toast = useToast();
  const { autenticado } = useAuth();
  const enMarco = dentroDeMarco();
  const ruta = RUTAS[entidad];
  const alta = id === "nuevo";
  const acreedor = consulta.get("acreedor") === "1";
  const pestana = consulta.get("pestana") ?? undefined;
  // undefined mientras carga; null en un alta.
  const [tercero, setTercero] = useState<Cliente | Proveedor | FormaPago | Comercial | Zona | Transportista | TipoTercero | Agricultor | EntidadBancaria | Articulo | UnidadMedida | Marca | Fabricante | Familia | Caracteristica | Tarifa | FichaDeSerie | CargoDefecto | null | undefined>(alta ? null : undefined);
  // Alta de un artículo copiado de otro: undefined mientras se lee el original.
  const idCopia = entidad === "articulo" && alta ? consulta.get("copia") : null;
  const [copia, setCopia] = useState<Articulo | null | undefined>(idCopia ? undefined : null);
  const [error, setError] = useState(ruta ? "" : "Esta ficha no existe.");
  // Alta de una forma de pago: el código que tomará si no se escribe otro.
  const [codigoSiguiente, setCodigoSiguiente] = useState<string | undefined>();
  // Ficha de un tipo: los demás tipos, para pasarle sus clientes y proveedores a otro.
  const [tipos, setTipos] = useState<TipoTercero[]>([]);

  // En el marco, el fondo es transparente: se ve la pantalla de la interfaz clásica detrás.
  useEffect(() => {
    if (!enMarco) return;
    document.documentElement.classList.add("embebida");
    return () => document.documentElement.classList.remove("embebida");
  }, [enMarco]);

  useEffect(() => {
    if (enMarco && !autenticado) avisarMarco("sin-sesion");
  }, [enMarco, autenticado]);

  useEffect(() => {
    if (!ruta || alta || !autenticado || entidad === PERIODICA) return;
    let vigente = true;
    api
      .get<Cliente | Proveedor | FormaPago | Comercial | Zona | Transportista | TipoTercero | Agricultor | EntidadBancaria | Articulo | UnidadMedida | Marca | Fabricante | Familia | Caracteristica | Tarifa | FichaDeSerie | CargoDefecto>(`${LECTURAS[entidad] ?? ruta}/${id}`)
      .then((t) => vigente && setTercero(t))
      .catch((e: Error) => vigente && setError(e.message || "No se pudo abrir la ficha."));
    return () => {
      vigente = false;
    };
  }, [ruta, entidad, id, alta, autenticado]);

  useEffect(() => {
    if (!idCopia || !autenticado) return;
    let vigente = true;
    api.get<Articulo>(`/productos/${idCopia}`)
      .then((a) => vigente && setCopia(a))
      .catch((e: Error) => vigente && setError(e.message || "No se pudo leer el artículo que se quiere duplicar."));
    return () => {
      vigente = false;
    };
  }, [idCopia, autenticado]);

  useEffect(() => {
    if (entidad !== "forma-pago" || !alta || !autenticado) return;
    api.get<FormaPago[]>("/formas-pago?inactivas=true").then((f) => setCodigoSiguiente(siguienteCodigo(f ?? []))).catch(() => undefined);
  }, [entidad, alta, autenticado]);

  useEffect(() => {
    if (entidad !== "tipo-tercero" || !autenticado) return;
    api.get<TipoTercero[]>("/tipos-tercero").then((t) => setTipos(t ?? [])).catch(() => undefined);
  }, [entidad, autenticado]);

  function terminar(accion: AccionFicha, mensaje?: string, idGuardado?: string) {
    if (enMarco) {
      avisarMarco(accion, { mensaje, id: idGuardado });
      return;
    }
    if (mensaje) toast(mensaje, "ok");
    navegar(entidad === "proveedor" && (acreedor || (tercero as Proveedor | null)?.esAcreedor) ? "/acreedores" : ruta ?? "/inicio");
  }

  if (!autenticado) return enMarco ? null : <Navigate to="/login" replace />;

  if (error) {
    return (
      <div className="ficha-fondo">
        <div className="ficha ficha-aviso" role="alertdialog" aria-label="No se pudo abrir la ficha">
          <p role="alert">{error}</p>
          <div className="ficha-pie">
            <button className="btn small" onClick={() => terminar("cerrada")}>Cerrar</button>
          </div>
        </div>
      </div>
    );
  }

  if (entidad === MOSTRADOR) return <div className="mostrador-entero"><Mostrador onSalir={() => terminar("cerrada")} /></div>;
  if (entidad === PERIODICA) {
    return <FichaFacturaPeriodica id={alta ? null : id} consulta={consulta} onCerrar={() => terminar("cerrada")} onCambio={() => enMarco && avisarMarco("cambio")} onCreada={(r) => terminar("guardada", "Factura periódica creada.", r.id)} />;
  }
  if (tercero === undefined || copia === undefined) return <div className="ficha-fondo" aria-busy="true" />;

  const comun = {
    pestana,
    onCerrar: () => terminar("cerrada"),
    onCambio: () => {
      if (enMarco) avisarMarco("cambio");
    },
  };
  if (entidad === "forma-pago") {
    return (
      <FichaFormaPago
        forma={tercero as FormaPago | null}
        siguienteCodigo={codigoSiguiente}
        inicial={pestana}
        onCerrar={comun.onCerrar}
        onGuardado={(f, mensaje) => terminar("guardada", mensaje, f?.id)}
      />
    );
  }
  if (entidad === "zona-reparto") {
    return <FichaZona {...comun} zona={tercero as Zona | null} onGuardado={(z, mensaje) => terminar("guardada", mensaje, z?.id)} />;
  }
  if (entidad === "tipo-tercero") {
    return <FichaTipoTercero {...comun} tipo={tercero as TipoTercero | null} tipos={tipos} onGuardado={(t, mensaje) => terminar("guardada", mensaje, t?.id)} />;
  }
  if (entidad === "entidad-bancaria") {
    return <FichaEntidadBancaria {...comun} entidad={tercero as EntidadBancaria | null} onGuardado={(b, mensaje) => terminar("guardada", mensaje, b?.id)} />;
  }
  if (entidad === "agricultor") {
    return <FichaAgricultor {...comun} agricultor={tercero as Agricultor | null} onGuardado={(a, mensaje) => terminar("guardada", mensaje, a?.id)} />;
  }
  if (entidad === "articulo") {
    return <FichaArticulo {...comun} articulo={tercero as Articulo | null} copiaDe={copia} onGuardado={(a, mensaje) => terminar("guardada", mensaje, a?.id)} />;
  }
  if (entidad === "unidad-medida") {
    return <FichaUnidadMedida {...comun} unidad={tercero as UnidadMedida | null} onGuardado={(u, mensaje) => terminar("guardada", mensaje, u?.id)} />;
  }
  if (entidad === "marca") {
    return <FichaMarca {...comun} marca={tercero as Marca | null} onGuardado={(m, mensaje) => terminar("guardada", mensaje, m?.id)} />;
  }
  if (entidad === "fabricante") {
    return <FichaFabricante {...comun} fabricante={tercero as Fabricante | null} onGuardado={(f, mensaje) => terminar("guardada", mensaje, f?.id)} />;
  }
  if (entidad === "mercancia") {
    return <FichaMercancia {...comun} mercancia={tercero as CodigoMercancia | null} onGuardado={(m, mensaje) => terminar("guardada", mensaje, m?.id)} />;
  }
  if (entidad === "peligrosa") {
    return <FichaPeligrosa {...comun} mercancia={tercero as MercanciaPeligrosa | null} onGuardado={(m, mensaje) => terminar("guardada", mensaje, m?.id)} />;
  }
  if (entidad === "caracteristica") {
    return <FichaCaracteristica {...comun} caracteristica={tercero as Caracteristica | null} onGuardado={(c, mensaje) => terminar("guardada", mensaje, c?.id)} />;
  }
  if (entidad === "serie") {
    return <FichaSerie {...comun} serie={(tercero as FichaDeSerie | null)?.serie ?? null} onGuardado={(mensaje) => terminar("guardada", mensaje)} />;
  }
  if (entidad === "cargo-defecto") {
    return <FichaCargoDefecto {...comun} cargo={tercero as CargoDefecto | null} onGuardado={(c, mensaje) => terminar("guardada", mensaje, c?.id)} />;
  }
  if (entidad === "tarifa") {
    return (
      <FichaTarifa {...comun} key={id} tarifa={tercero as Tarifa | null} onGuardado={(t, mensaje) => terminar("guardada", mensaje, t?.id)}
        onCreada={(t, mensaje) => {
          // Se queda abierta para poner sus precios.
          comun.onCambio();
          toast(mensaje, "ok");
          setTercero(t);
          navegar(`/ficha/tarifa/${t.id}?pestana=precios`, { replace: true });
        }} />
    );
  }
  if (entidad === "familia") {
    return (
      <FichaFamilia {...comun} familia={tercero as Familia | null} padreId={consulta.get("padre") ?? undefined}
        onGuardado={(f, mensaje) => terminar("guardada", mensaje, f?.id)} />
    );
  }
  if (entidad === "transportista") {
    return <FichaTransportista {...comun} transportista={tercero as Transportista | null} onGuardado={(t, mensaje) => terminar("guardada", mensaje, t?.id)} />;
  }
  if (entidad === "carta-porte") {
    return (
      <FichaCartaPorte {...comun} cartaId={alta ? null : id} documentos={alta ? documentosDeConsulta(consulta) : undefined}
        onGuardado={(mensaje) => terminar("guardada", mensaje)} />
    );
  }
  if (entidad === "comercial") {
    const desde = consulta.get("desde");
    const hasta = consulta.get("hasta");
    return (
      <FichaComercial {...comun} comercial={tercero as Comercial | null} periodoLiquidacion={desde && hasta ? { desde, hasta } : undefined}
        onGuardado={(c, mensaje) => terminar("guardada", mensaje, c?.id)} />
    );
  }
  return entidad === "cliente" ? (
    <FichaCliente {...comun} cliente={tercero as Cliente | null} onGuardado={(c, mensaje) => terminar("guardada", mensaje, c?.id)} />
  ) : (
    <FichaProveedor {...comun} proveedor={tercero as Proveedor | null} acreedor={acreedor} onGuardado={(p, mensaje) => terminar("guardada", mensaje, p?.id)} />
  );
}

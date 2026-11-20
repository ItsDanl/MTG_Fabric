package org.jupnp.support.model;
/** DEV STAND-IN ONLY: jupnp (UPnP port mapping for Forge's own online play). Not used by our bridge. */
public class PortMapping {
    public enum Protocol { TCP, UDP }
    public PortMapping(int port, String internalClient, Protocol protocol, String description) {}
}

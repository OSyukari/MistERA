local s,id,T=c39701,39701,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,T.palace)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,
		function(e,tp) T.add(tp,s.trap,LOCATION_DECK) end,
		function(e,tp) return Duel.IsExistingMatchingCard(s.trap,tp,LOCATION_DECK,0,1,nil) end)
	T.aura(c,EFFECT_CANNOT_BE_EFFECT_TARGET,LOCATION_MZONE,LOCATION_FZONE,0,s.field,1)
	T.aura(c,EFFECT_INDESTRUCTABLE,LOCATION_MZONE,LOCATION_FZONE,0,s.field,1)
end
function s.field(e,c) return c:IsCode(99700) end
function s.trap(c) return T.card(c) and c:IsType(TYPE_TRAP) and c:IsAbleToHand() end

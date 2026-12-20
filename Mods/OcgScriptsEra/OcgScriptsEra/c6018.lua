-- Sisterhood Hinata
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	tr.sister(c)
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_ONFIELD,s.search,s.canSearch,nil,s.cost))
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToHandAsCost() end
	Duel.SendtoHand(e:GetHandler(),nil,REASON_COST)
end
function s.filter(c) return c:IsSetCard(Era.SET_TRINITY) and c:IsType(TYPE_SPELL) and c:IsAbleToHand() end
function s.canSearch(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.search(e,tp)
	tr.search(tp,s.filter)
	tr.lock(e:GetHandler(),tp,true)
end

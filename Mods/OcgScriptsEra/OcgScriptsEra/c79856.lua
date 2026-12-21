local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local function present(_,tp) return M.has(tp,79690) end
	local function educate(e,tp)
		local n=Duel.GetMatchingGroupCount(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_DRAGONMAID) end,tp,LOCATION_ONFIELD,0,nil)
		local zone=Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)>40 and LOCATION_HAND or LOCATION_DECK
		M.create(1-tp,zone,n,M.service)
	end
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id,educate)
	e:SetCondition(present)
	c:RegisterEffect(e)
	local gy=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_PHASE+PHASE_END,LOCATION_GRAVE,id+100000,educate)
	gy:SetCondition(present)
	c:RegisterEffect(gy)
	M.stat(c,LOCATION_GRAVE,true,Era.IsEraCard,function(e)
		return Duel.GetMatchingGroupCount(M.is,e:GetHandlerPlayer(),0,LOCATION_GRAVE,nil)*100
	end)
end

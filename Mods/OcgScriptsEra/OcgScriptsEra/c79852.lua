local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,function(e,tp)
		local n=0
		for _,set in ipairs({SET_ALIVE,SET_MC}) do
			n=n+Duel.GetMatchingGroupCount(function(tc)
				return tc:IsSetCard(set) and (tc:IsFaceup() or tc:IsLocation(LOCATION_GRAVE))
			end,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,nil)
		end
		if M.has(tp,79695) then n=n+3
		else M.search(tp,LOCATION_DECK+LOCATION_GRAVE,function(tc) return tc:IsCode(79695) end,true) end
		local streams=Duel.GetMatchingGroupCount(function(tc) return tc:IsFaceup() and tc:IsCode(59645,59646) end,tp,LOCATION_SZONE,0,nil)
		M.create(1-tp,LOCATION_HAND,n*math.max(1,streams),M.standard)
	end)
	c:RegisterEffect(e)
	local loc=LOCATION_DECK+LOCATION_GRAVE
	local function valid(tc,e,tp)
		return tc:IsSetCard(SET_LIVE_TWIN) and tc:IsType(TYPE_MONSTER) and M.spfilter(tc,e,tp)
	end
	local sp=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,nil,function(e,tp)
		M.summonOne(e,tp,loc,valid,true)
	end)
	sp:SetCost(M.banish)
	sp:SetCategory(CATEGORY_SPECIAL_SUMMON)
	sp:SetCondition(function(_,tp) return M.has(tp,79695) end)
	sp:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(valid,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
	end)
	c:RegisterEffect(sp)
end

local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,M.is,1,1)
	local function adapter(tc) return tc:IsCode(79850) and tc:IsAbleToHand() end
	local search=M.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,nil,id,function(_,tp)
		M.search(tp,LOCATION_DECK,adapter)
	end)
	search:SetProperty(EFFECT_FLAG_DELAY)
	search:SetCondition(function(_,tp) return c:IsSummonType(SUMMON_TYPE_LINK) end)
	search:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	search:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(adapter,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	c:RegisterEffect(search)
	local function valid(tc,e,tp) return M.mon(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	local sp=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,id+100000,function(e,tp)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then M.summonOne(e,tp,LOCATION_DECK,valid,true) end
	end)
	sp:SetCategory(CATEGORY_SPECIAL_SUMMON)
	sp:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return c:IsReleasable() and Duel.GetMZoneCount(tp,c)>0 end
		Duel.Release(c,REASON_COST)
	end)
	sp:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(valid,tp,LOCATION_DECK,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
	end)
	c:RegisterEffect(sp)
end

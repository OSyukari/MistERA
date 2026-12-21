local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local function ready(_,tp) return M.drug(1-tp)>=10 end
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,function(e,tp)
		local channel=M.has(tp,79695) and 0x10000 or 0
		local candle=M.has(tp,79859) and 0x20000 or 0
		Era.Trigger(c,"massage",nil,M.drug(1-tp)+channel+candle)
	end)
	e:SetCondition(ready)
	c:RegisterEffect(e)
	local loc=LOCATION_GRAVE+LOCATION_REMOVED
	local function plant(tc,e,tp)
		return tc:IsFaceup() and tc:IsRace(RACE_PLANT) and tc:IsLevelBelow(3) and M.spfilter(tc,e,tp)
	end
	local sp=M.effect(c,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_GRAVE,id,function(e,tp)
		if M.summonOne(e,tp,loc,plant) then
			Era.Trigger(c,"contaminate",nil,2)
			Duel.Recover(tp,M.drug(1-tp)*50,REASON_EFFECT)
		end
	end)
	sp:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RECOVER)
	sp:SetCondition(function(e,tp) return ready(e,tp) and Duel.IsMainPhase() end)
	sp:SetCost(M.banish)
	sp:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(plant,tp,loc,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,loc)
		Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,M.drug(1-tp)*50)
	end)
	c:RegisterEffect(sp)
end

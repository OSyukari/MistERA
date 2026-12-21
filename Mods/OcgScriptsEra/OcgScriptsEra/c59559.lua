-- Negustar Anusphere
local s,id=GetID()
local places=LOCATION_DECK+LOCATION_GRAVE
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,function(tc)
		return tc:IsLinkSetCard(SET_GUSTO) and tc:IsType(TYPE_TUNER) and tc:IsLevelBelow(4)
	end,1,1)
	local aroused=Effect.CreateEffect(c)
	aroused:SetType(EFFECT_TYPE_SINGLE)
	aroused:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	aroused:SetCode(EFFECT_ERA_AROUSED)
	aroused:SetRange(LOCATION_MZONE)
	aroused:SetCondition(function() return c:IsAttackPos() end)
	c:RegisterEffect(aroused)
	local name=aroused:Clone()
	name:SetCode(EFFECT_CHANGE_CODE)
	name:SetValue(72439556)
	c:RegisterEffect(name)
	for _,set in ipairs({SET_NEGUSTAR,SET_ANUSPHERE}) do
		local keep=aroused:Clone()
		keep:SetCode(EFFECT_ADD_SETCODE)
		keep:SetValue(set)
		c:RegisterEffect(keep)
	end
	local lock=aroused:Clone()
	lock:SetCode(EFFECT_CANNOT_ATTACK)
	lock:SetCondition(function() return c:IsAttackPos() and not c:IsHasEffect(EFFECT_MUST_ATTACK) end)
	c:RegisterEffect(lock)
	local summon=Effect.CreateEffect(c)
	summon:SetType(EFFECT_TYPE_IGNITION)
	summon:SetRange(LOCATION_MZONE)
	summon:SetCountLimit(1,id)
	summon:SetCategory(CATEGORY_SPECIAL_SUMMON)
	summon:SetCost(s.cost)
	summon:SetTarget(s.target)
	summon:SetOperation(s.summon)
	c:RegisterEffect(summon)
end
function s.tailwind(tc)
	return tc:IsCode(1187243) and tc:IsAbleToGraveAsCost()
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsReleasable() and Duel.GetMZoneCount(tp,c)>0
		and Duel.IsExistingMatchingCard(s.tailwind,tp,LOCATION_DECK,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	Duel.SendtoGrave(Duel.SelectMatchingCard(tp,s.tailwind,tp,LOCATION_DECK,0,1,1,nil),REASON_COST)
	Duel.Release(c,REASON_COST)
end
function s.filter(tc,e,tp)
	return tc:IsSetCard(SET_GUSTO) and tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)
		and tc:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,places,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,places)
end
function s.summon(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.filter),tp,places,0,1,1,nil,e,tp):GetFirst()
	if tc then Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP) end
end

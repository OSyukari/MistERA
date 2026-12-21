--ィークギア・ウェアドッグゴーレム (MadMachine Weredog Golem)
function c39906.initial_effect(c)
	Era.MachineEnd(c)
	Era.MachineDefeated(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① In GY when opponent Special Summons a monster (HOPT): SS self (cannot be used as material)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetRange(LOCATION_GRAVE)
	e1:SetCountLimit(1,39906)
	e1:SetCondition(c39906.spcon)
	e1:SetTarget(c39906.sptg)
	e1:SetOperation(c39906.spop)
	c:RegisterEffect(e1)
	--② Banish self from field (HOPT): SS 1 other MadMachine from hand/GY, arouse it + 1 Aphrodisiac Counter
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39906+100)
	e2:SetCost(c39906.repcost)
	e2:SetTarget(c39906.reptg)
	e2:SetOperation(c39906.repop)
	c:RegisterEffect(e2)
	--③ When this card battles: arouse all gendered opponent monsters
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_BATTLE_START)
	e3:SetCondition(c39906.batcon)
	e3:SetOperation(c39906.batop)
	c:RegisterEffect(e3)
end
function c39906.spcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(Card.IsSummonPlayer,1,nil,1-tp)
end
function c39906.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39906.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.CannotBeMaterial(c,c)
	end
end
function c39906.repfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and not c:IsCode(39906) and c:IsType(TYPE_MONSTER)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39906.repcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToRemoveAsCost() end
	Duel.Remove(c,POS_FACEUP,REASON_COST)
end
function c39906.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetMZoneCount(tp,e:GetHandler())>0
		and Duel.IsExistingMatchingCard(c39906.repfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
end
function c39906.repop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39906.repfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.SetAroused(tc,c,nil,true,c)
		Era.AddAphrodisiacCounter(tc,c,1,c)
		Era.Trigger(c,"awaken",tc,tc:GetCounter(COUNTER_APHRODISIAC),c)
	end
end
function c39906.genfilter(c)
	return c:IsFaceup() and Era.IsGendered(c)
end
function c39906.batcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(c39906.genfilter,tp,0,LOCATION_MZONE,1,nil)
end
function c39906.batop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(c39906.genfilter,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.SetAroused(tc,c,nil,false,c)
	end
end

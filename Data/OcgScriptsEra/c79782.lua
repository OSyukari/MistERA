--エクソシスター・ポリューション (79782)
local s,id=c79782,79782
function s.initial_effect(c)
	--① Either Main Phase, pay 800 LP: shuffle 2 Lv4 Crysisters from GY to Deck; Xyz Summon 1 Rank 4 Exosister Xyz
	--   (Awakened, treated as Catharsister, +1 overlay material token); LIGHT/DARK Extra Deck lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TODECK+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMING_MAIN_END+TIMINGS_CHECK_MONSTER)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.con1)
	e1:SetCost(s.cost1)
	e1:SetTarget(s.tg1)
	e1:SetOperation(s.op1)
	c:RegisterEffect(e1)
	--② Your Main Phase, pay 800 LP, shuffle self from GY to Deck: shuffle 2 different-name Rank 4 Exosister Xyz + 1 Evil Spirit Monster S/T from GY;
	--   Synchro Summon 1 "Catharsister" Synchro Monster from Extra Deck; LIGHT/DARK Extra Deck lock
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetCost(s.cost2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
end
function s.con1(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function s.cost1(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,800) end
	Duel.PayLPCost(tp,800)
end
function s.cryfilter(c)
	return c:IsSetCard(SET_CRYSISTER) and c:IsType(TYPE_MONSTER) and c:IsLevel(4) and c:IsAbleToDeck()
end
function s.xyzfilter(c,e,tp)
	return c:IsSetCard(SET_EXOSISTER) and c:IsType(TYPE_XYZ) and c:IsRank(4)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end
function s.tg1(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cryfilter,tp,LOCATION_GRAVE,0,2,nil)
		and Duel.IsExistingMatchingCard(s.xyzfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,2,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.splimit(e,c)
	return c:IsLocation(LOCATION_EXTRA) and not c:IsAttribute(ATTRIBUTE_LIGHT+ATTRIBUTE_DARK)
end
function s.applyLock(c,tp)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetTargetRange(1,0)
	e1:SetTarget(s.splimit)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
function s.op1(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local mg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.cryfilter),tp,LOCATION_GRAVE,0,2,2,nil)
	if #mg==2 and Duel.SendtoDeck(mg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==2 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local xg=Duel.SelectMatchingCard(tp,s.xyzfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
		local sc=xg:GetFirst()
		if sc then
			sc:SetMaterial(mg)
			if Duel.SpecialSummon(sc,SUMMON_TYPE_XYZ,tp,tp,false,false,POS_FACEUP)>0 then
				sc:CompleteProcedure()
				Era.AwakenExosister(sc)
				Era.AddXyzMaterial(sc,tp,1)
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_ADD_SETCODE)
				e1:SetValue(SET_CATHARSISTER)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				sc:RegisterEffect(e1)
				Era.Trigger(e:GetHandler(),"pollute",sc,0,Era.EvilSpiritDoer(tp,e:GetHandler()))
			end
		end
	end
	s.applyLock(e:GetHandler(),tp)
end
function s.cost2(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.CheckLPCost(tp,800) and c:IsAbleToDeckAsCost() end
	Duel.PayLPCost(tp,800)
	Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.exoxyzfilter(c)
	return c:IsSetCard(SET_EXOSISTER) and c:IsType(TYPE_XYZ) and c:IsRank(4) and c:IsAbleToDeck()
end
function s.esfilter(c)
	return Era.IsEvilSpiritMonsterST(c) and c:IsAbleToDeck()
end
function s.synfilter(c,e,tp)
	return c:IsSetCard(SET_CATHARSISTER) and c:IsType(TYPE_SYNCHRO)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_SYNCHRO,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local xg=Duel.GetMatchingGroup(s.exoxyzfilter,tp,LOCATION_GRAVE,0,nil)
		return xg:GetClassCount(Card.GetCode)>=2
			and Duel.IsExistingMatchingCard(s.esfilter,tp,LOCATION_GRAVE,0,1,nil)
			and Duel.IsExistingMatchingCard(s.synfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,3,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local xg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.exoxyzfilter),tp,LOCATION_GRAVE,0,nil)
	local eg_es=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.esfilter),tp,LOCATION_GRAVE,0,nil)
	if xg:GetClassCount(Card.GetCode)>=2 and #eg_es>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g1=xg:SelectSubGroup(tp,aux.dncheck,false,2,2)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local g2=eg_es:Select(tp,1,1,nil)
		g1:Merge(g2)
		if Duel.SendtoDeck(g1,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==3 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=Duel.SelectMatchingCard(tp,s.synfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
			local sc=sg:GetFirst()
			if sc then
				sc:SetMaterial(g1)
				if Duel.SpecialSummon(sc,SUMMON_TYPE_SYNCHRO,tp,tp,false,false,POS_FACEUP)>0 then
					sc:CompleteProcedure()
				end
			end
		end
	end
	s.applyLock(e:GetHandler(),tp)
end

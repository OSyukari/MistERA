-- Climax Magic Fusion (79814)
-- JP 79814_絶頂魔導融合.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	-- Can activate from hand during opponent's turn while Climax Magic Laboratory is on your field
	local eh=Effect.CreateEffect(c)
	eh:SetType(EFFECT_TYPE_SINGLE)
	eh:SetCode(EFFECT_QP_ACT_IN_NTPHAND)
	eh:SetCondition(function(e) return Era.ClimaxMagic.HasLab(e:GetHandlerPlayer()) end)
	c:RegisterEffect(eh)
	-- ①: Fusion Summon 1 Climax Magic Fusion Monster by shuffling materials from field/GY/face-up EX/opp SZone into Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON+CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.mfilter(c,e)
	if not c:IsAbleToDeck() or (e and c:IsImmuneToEffect(e)) then return false end
	if c:IsLocation(LOCATION_EXTRA) then return c:IsFaceup() and c:IsType(TYPE_MONSTER) end
	if c:IsLocation(LOCATION_SZONE) then
		return c:IsFaceup() and (c:IsOriginalType(TYPE_MONSTER) or c:IsCode(179813,159837))
	end
	return c:IsType(TYPE_MONSTER)
end
function s.spfilter(c,e,tp,m,chkf)
	return c:IsType(TYPE_FUSION) and c:IsSetCard(SET_CLIMAX_MAGIC)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and c:CheckFusionMaterial(m,nil,chkf)
end
function s.ctfilter(c,tp)
	return c:IsFaceup() and c:IsCanRemoveCounter(tp,0x1,3,REASON_EFFECT)
end
function s.getmg(tp,e)
	local mg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.mfilter),tp,LOCATION_MZONE+LOCATION_SZONE+LOCATION_GRAVE+LOCATION_EXTRA,LOCATION_SZONE,nil,e)
	return mg
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local chkf=tp
		local mg=s.getmg(tp,nil)
		if Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg,chkf) then return true end
		-- Check if removing 3 Spell Counters to add Duelist (9990) enables Fusion Summoning 59837
		if Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp)
			and Duel.IsExistingMatchingCard(function(sc)
				return sc:IsCode(59837) and sc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
					and Duel.GetLocationCountFromEx(tp,tp,nil,sc)>0
			end,tp,LOCATION_EXTRA,0,1,nil)
			and mg:IsExists(Era.IsFemale,1,nil) then
			return true
		end
		return false
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_MZONE+LOCATION_SZONE+LOCATION_GRAVE+LOCATION_EXTRA)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		local tc=Duel.SelectMatchingCard(tp,s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil,tp):GetFirst()
		if tc and tc:RemoveCounter(tp,0x1,3,REASON_EFFECT) then
			local tk=Duel.CreateToken(tp,9990)
			Duel.SendtoExtraP(tk,tp,REASON_EFFECT)
		end
	end
	local chkf=tp
	local mg=s.getmg(tp,e)
	local sg=Duel.GetMatchingGroup(s.spfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg,chkf)
	if #sg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=sg:Select(tp,1,1,nil):GetFirst()
	if not sc then return end
	local mat
	if sc:IsCode(59837) then
		-- Enforce 9990 + 1+ differently-named Female monsters
		local g9990=mg:Filter(Card.IsFusionCode,nil,9990)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
		local m1=g9990:Select(tp,1,1,nil)
		local fems=mg:Filter(Era.IsFemale,m1:GetFirst())
		local maxc=fems:GetClassCount(Card.GetCode)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
		local m2=fems:SelectSubGroup(tp,aux.dncheck,false,1,maxc)
		if not m2 or #m2==0 then return end
		mat=m1+m2
	else
		mat=Duel.SelectFusionMaterial(tp,sc,mg,nil,chkf)
	end
	if not mat or #mat==0 then return end
	sc:SetMaterial(mat)
	Duel.SendtoDeck(mat,nil,SEQ_DECKSHUFFLE,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	Duel.SpecialSummon(sc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)
	sc:CompleteProcedure()
end

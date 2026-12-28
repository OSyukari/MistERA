--59732 ハイブリッド・ドラゴンハーピィ (Hybrid Dragon Harpie)
local s,id=GetID()
local COUNTER_HYBRID=COUNTER_HYBRID or 0x1e0a
function s.initial_effect(c)
	c:EnableReviveLimit()
	c:SetSPSummonOnce(id)
	c:EnableCounterPermit(COUNTER_HYBRID,LOCATION_MZONE)
	--Fusion Materials: 1 WIND female "Harpie" monster + 1 male Dragon monster
	aux.AddFusionProcFun2(c,s.mat1,s.mat2,true)
	--Alternative Contact Fusion from GY (HOPT): banish materials from GY to Fusion Summon; WIND-only SS lock for rest of turn
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetCategory(CATEGORY_REMOVE+CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	e0:SetType(EFFECT_TYPE_IGNITION)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,id)
	e0:SetTarget(s.fustg)
	e0:SetOperation(s.fusop)
	c:RegisterEffect(e0)
	--① Quick Effect (soft OPT): place 1 "Harpie" card from GY/banishment on bottom of Deck; place 1 opponent S/T on bottom of Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1)
	e1:SetTarget(s.tdtg)
	e1:SetOperation(s.tdop)
	c:RegisterEffect(e1)
	--② Mandatory when an attack is declared involving this card and an opponent's male monster: destroy it, burn equal to its ATK, place 1 Hybrid Counter
	-- (Follows JP CARD_EXPLANATION_59732 L80-81; JP CARDCAN L156 had a 牝性 typo and CARDEFFECT omitted the burn.)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetCategory(CATEGORY_DESTROY+CATEGORY_DAMAGE+CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetCondition(s.descon)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EVENT_BE_BATTLE_TARGET)
	c:RegisterEffect(e2b)
	--③ End Phase (HOPT): remove 1 Hybrid Counter; SS 1 Level 4 or lower "Harpie" monster from Deck
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,3))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+200000000)
	e3:SetCost(s.spcost)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
end

function s.mat1(c)
	return c:IsFusionAttribute(ATTRIBUTE_WIND) and c:IsFusionSetCard(SET_HARPIE) and Era.IsFemale(c)
end

function s.mat2(c)
	return c:IsRace(RACE_DRAGON) and Era.IsMale(c)
end

function s.gyfilter1(c,g)
	return s.mat1(c) and c:IsAbleToRemove() and g:IsExists(s.gyfilter2,1,c)
end

function s.gyfilter2(c)
	return s.mat2(c) and c:IsAbleToRemove()
end

function s.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		if Duel.GetLocationCountFromEx(tp,tp,nil,c)<=0 then return false end
		if not c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) then return false end
		local g=Duel.GetMatchingGroup(Card.IsType,tp,LOCATION_GRAVE,0,nil,TYPE_MONSTER)
		return g:IsExists(s.gyfilter1,1,nil,g)
	end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,2,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_EXTRA)
end

function s.fusop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCountFromEx(tp,tp,nil,c)<=0 then return end
	if not c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(Card.IsType),tp,LOCATION_GRAVE,0,nil,TYPE_MONSTER)
	if not g:IsExists(s.gyfilter1,1,nil,g) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g1=g:FilterSelect(tp,s.gyfilter1,1,1,nil,g)
	local mc1=g1:GetFirst()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g2=g:FilterSelect(tp,s.gyfilter2,1,1,mc1)
	g1:Merge(g2)
	c:SetMaterial(g1)
	if Duel.Remove(g1,POS_FACEUP,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)==2 then
		if Duel.SpecialSummon(c,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
			c:CompleteProcedure()
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_FIELD)
			e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET+EFFECT_FLAG_OATH)
			e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
			e1:SetTargetRange(1,0)
			e1:SetTarget(function(_,sc) return not sc:IsAttribute(ATTRIBUTE_WIND) end)
			e1:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(e1,tp)
		end
	end
end

function s.tdfilter(c)
	return c:IsSetCard(SET_HARPIE) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsAbleToDeck()
end

function s.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.tdfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil)
			and Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,0,LOCATION_SZONE,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,2,PLAYER_ALL,LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_SZONE)
end

function s.tdop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.tdfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,1,nil)
	if #g>0 and Duel.SendtoDeck(g,nil,SEQ_DECKBOTTOM,REASON_EFFECT)>0 then
		local tc=g:GetFirst()
		if tc:IsLocation(LOCATION_DECK+LOCATION_EXTRA) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
			local og=Duel.SelectMatchingCard(tp,Card.IsAbleToDeck,tp,0,LOCATION_SZONE,1,1,nil)
			if #og>0 then
				Duel.SendtoDeck(og,nil,SEQ_DECKBOTTOM,REASON_EFFECT)
			end
		end
	end
end

function s.descon(e,tp,eg,ep,ev,re,r,rp)
	local bc=e:GetHandler():GetBattleTarget()
	return bc and bc:IsControler(1-tp) and bc:IsFaceup() and Era.IsMale(bc)
end

function s.destg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local bc=e:GetHandler():GetBattleTarget()
	if bc then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,bc,1,0,0)
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,math.max(0,bc:GetAttack()))
	end
end

function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if bc and bc:IsRelateToBattle() then
		local atk=math.max(0,bc:GetAttack())
		if Duel.Destroy(bc,REASON_EFFECT)>0 then
			if atk>0 then Duel.Damage(1-tp,atk,REASON_EFFECT) end
			if c:IsRelateToEffect(e) and c:IsFaceup() then
				c:AddCounter(COUNTER_HYBRID,1)
			end
		end
	end
end

function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsCanRemoveCounter(tp,COUNTER_HYBRID,1,REASON_COST) end
	e:GetHandler():RemoveCounter(tp,COUNTER_HYBRID,1,REASON_COST)
end

function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_HARPIE) and c:IsLevelBelow(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end

function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK)
end

function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end

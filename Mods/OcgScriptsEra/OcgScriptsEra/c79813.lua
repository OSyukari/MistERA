-- Climax Magic Dimension Magic (79813)
-- JP 79813_絶頂魔導次元淫術.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	-- Can activate from hand during opponent's turn while Climax Magic Laboratory is on your field
	local eh=Effect.CreateEffect(c)
	eh:SetType(EFFECT_TYPE_SINGLE)
	eh:SetCode(EFFECT_QP_ACT_IN_NTPHAND)
	eh:SetCondition(function(e) return Era.ClimaxMagic.HasLab(e:GetHandlerPlayer()) end)
	c:RegisterEffect(eh)
	-- ①: Convert 1 gendered non-Token card on opponent's field (except FZone) or GY into 179813 in opponent's S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ②: In GY (Main Phase): remove all Spell Counters from 1 Climax Magic card in either S/T Zone and gain cnt*300 LP
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end

function s.convfilter(c,e)
	return not c:IsType(TYPE_TOKEN) and not c:IsLocation(LOCATION_FZONE)
		and Era.IsGendered(c) and not c:IsImmuneToEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.convfilter,tp,0,LOCATION_MZONE+LOCATION_SZONE+LOCATION_GRAVE,1,nil,e)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.convfilter),tp,0,LOCATION_MZONE+LOCATION_SZONE+LOCATION_GRAVE,1,1,nil,e):GetFirst()
	if not tc then return end
	local isFem=Era.IsFemale(tc)
	if Era.ClimaxMagic.ConvertToPowerSource(tc,tp) then
		local paired=isFem and Era.ClimaxMagic.OwnerHasPenis(tp)
		local trig=paired and (Duel.GetLP(tp)>=20000 and "capture_sex_mega" or "capture_sex") or "capture_mark"
		Era.Trigger(c,trig,tc,1,nil,tp)
	end
end

function s.ctfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_CLIMAX_MAGIC) and c:GetCounter(0x1)>0
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,300)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=Duel.SelectMatchingCard(tp,s.ctfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,1,nil):GetFirst()
	if not tc then return end
	local cnt=tc:GetCounter(0x1)
	if cnt>0 and tc:RemoveCounter(tp,0x1,cnt,REASON_EFFECT) then
		local paired=Era.IsFemale(tc) and Era.ClimaxMagic.OwnerHasPenis(tp)
		local trig=paired and (Duel.GetLP(tp)>=20000 and "harvest_sex_mega" or "harvest_sex") or "harvest_mark"
		Era.Trigger(c,trig,tc,cnt,nil,tp)
		Duel.Recover(tp,cnt*300,REASON_EFFECT)
	end
end

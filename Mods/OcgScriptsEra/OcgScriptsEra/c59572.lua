--59572 ハゥニィトリック・エンジェル (Hornytrick Angel of Mischief)
local s,id=GetID()
local SET_GHOSTRICK=SET_GHOSTRICK or 0x8d
local HT_ST_POOL={79765,99670,99671,99672}
function s.initial_effect(c)
	c:EnableReviveLimit()
	--① Quick Effect: Mill 1 Ghostrick card OR generate 1 random Hornytrick S/T in GY, then optionally flip 1 monster face-down
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.milltg)
	e1:SetOperation(s.millop)
	c:RegisterEffect(e1)
	--② End Phase while face-down Defense Position: Xyz Summon 1 Ghostrick Xyz on top of self + attach materials per face-down monster
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,4))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.xyzcon)
	e2:SetTarget(s.xyztg)
	e2:SetOperation(s.xyzop)
	c:RegisterEffect(e2)
	--③ GY: Target 1 S/T in opponent's GY; Set it to opponent's field (cannot activate) and SS self face-down
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,5))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,id+200000)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
	--④ End Phase reaction: dream prank on opponent's face-down Defense Position gendered monsters (works face-up or face-down)
	if not s.global_check then
		s.global_check=true
		local ge=Effect.CreateEffect(c)
		ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ge:SetCode(EVENT_PHASE+PHASE_END)
		ge:SetCountLimit(1)
		ge:SetOperation(s.reactop)
		Duel.RegisterEffect(ge,0)
	end
end
function s.tgfilter(c)
	return c:IsSetCard(SET_GHOSTRICK) and c:IsAbleToGrave()
end
function s.posfilter(c)
	return c:IsFaceup() and c:IsCanTurnSet()
end
function s.milltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
end
function s.millop(e,tp,eg,ep,ev,re,r,rp)
	local canMill=Duel.IsExistingMatchingCard(s.tgfilter,tp,LOCATION_DECK,0,1,nil)
	local opt=1
	if canMill then
		opt=Duel.SelectOption(tp,aux.Stringid(id,1),aux.Stringid(id,2))
	end
	if opt==0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,s.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then Duel.SendtoGrave(g,REASON_EFFECT) end
	else
		local code=HT_ST_POOL[math.random(#HT_ST_POOL)]
		local tk=Duel.CreateToken(tp,code)
		Duel.SendtoGrave(tk,REASON_EFFECT)
	end
	local pg=Duel.GetMatchingGroup(s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if #pg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
		local sg=pg:Select(tp,1,1,nil)
		Duel.ChangePosition(sg,POS_FACEDOWN_DEFENSE)
	end
end
function s.xyzcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPosition(POS_FACEDOWN_DEFENSE)
end
function s.xyzfilter(c,e,tp,mc)
	return c:IsSetCard(SET_GHOSTRICK) and c:IsType(TYPE_XYZ) and mc:IsCanBeXyzMaterial(c)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
end
function s.xyztg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(s.xyzfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.xyzop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsImmuneToEffect(e) or not c:IsControler(tp) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,s.xyzfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,c):GetFirst()
	if not sc then return end
	local mg=Group.FromCards(c)
	sc:SetMaterial(mg)
	Duel.Overlay(sc,mg)
	if Duel.SpecialSummon(sc,SUMMON_TYPE_XYZ,tp,tp,false,false,POS_FACEUP)>0 then
		sc:CompleteProcedure()
		local ct=Duel.GetMatchingGroupCount(Card.IsPosition,tp,LOCATION_MZONE,LOCATION_MZONE,nil,POS_FACEDOWN_DEFENSE)
		if ct>0 then
			Era.AddXyzMaterial(sc,tp,ct)
		end
	end
end
function s.opsetfilter(c,opp)
	return c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsSSetable(true,opp)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_GRAVE) and s.opsetfilter(chkc,1-tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEDOWN_DEFENSE)
		and Duel.IsExistingTarget(s.opsetfilter,tp,0,LOCATION_GRAVE,1,nil,1-tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectTarget(tp,s.opsetfilter,tp,0,LOCATION_GRAVE,1,1,nil,1-tp)
	Duel.SetOperationInfo(0,CATEGORY_LEAVE_GRAVE,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.SSet(tp,tc,1-tp)>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_CANNOT_TRIGGER)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEDOWN_DEFENSE)>0 then
			Duel.ConfirmCards(1-tp,c)
		end
	end
end
function s.reactfilter(c)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and Era.IsGendered(c)
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	for p=0,1 do
		local mine=Duel.GetMatchingGroup(function(mc) return mc:GetOriginalCode()==id end,p,LOCATION_MZONE,0,nil)
		if #mine>0 then
			local targets=Duel.GetMatchingGroup(s.reactfilter,p,0,LOCATION_MZONE,nil)
			for mc in aux.Next(mine) do
				for tc in aux.Next(targets) do
					if Era.Gender(tc)==ERA_GENDER_FEMALE then
						Era.Trigger(mc,"prank_f",tc,0,mc,p)
					else
						Era.Trigger(mc,"prank_m",tc,0,mc,p)
					end
				end
			end
		end
	end
end

--99635 嫔镇壶 (Pinzhen Pot)
local s,id=GetID()
function s.initial_effect(c)
	--Activate
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(e0)
	--Can be activated from hand if you control no monsters
	local eh=Effect.CreateEffect(c)
	eh:SetType(EFFECT_TYPE_SINGLE)
	eh:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	eh:SetCondition(function(e) return Duel.GetFieldGroupCount(e:GetHandlerPlayer(),LOCATION_MZONE,0)==0 end)
	c:RegisterEffect(eh)
	--① SOPT Quick: revive 1 non-Zombie Female from either GY (0/0, negated, Pinzhen, EP destroy) + Zombie EX lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetRange(LOCATION_SZONE)
	e1:SetCountLimit(1)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② HOPT Quick: when a card/effect with the same name as a "Pinzhen" monster you control activates -> negate & gain 1000 LP (+ recover Stamina/Energy)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.negcon)
	e2:SetTarget(s.negtg)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
	--③ Granted effect on all your "Pinzhen" cards: when a non-Zombie Female is destroyed by battle with your "Pinzhen" monster
	--   or by your "Pinzhen" card's effect, revive 1 same-name non-Zombie Female from either GY (0/0, negated, Pinzhen, EP destroy)
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_DESTROYED)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCondition(s.revcon)
	e3:SetTarget(s.revtg)
	e3:SetOperation(s.revop)
	c:RegisterEffect(e3)
end

function s.gyfilter(c,e,tp)
	return Era.PinzhenIsNonZombieFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_GRAVE) and s.gyfilter(chkc,e,tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingTarget(s.gyfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectTarget(tp,s.gyfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Era.PinzhenReviveVessel(c,tc,tp) then
		Era.Trigger(c,"activate",tc,0,c)
	end
	Era.PinzhenLockZombieEx(c,tp)
end

function s.matchesPinzhenMonster(mc,rc)
	if not (mc:IsFaceup() and mc:IsSetCard(SET_PINZHEN)) then return false end
	local r1,r2,r3=rc:GetCode(),rc:GetOriginalCode(),Era.OriginCode(rc)
	if mc:IsCode(r1) or (r2>0 and mc:IsCode(r2)) or (r3>0 and mc:IsCode(r3)) then return true end
	if rc:IsCode(mc:GetCode()) then return true end
	for _,code in ipairs(Era.PinzhenCollectCopiedCodes(mc)) do
		if code==r1 or code==r2 or code==r3 then return true end
	end
	return false
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	if not Duel.IsChainNegatable(ev) then return false end
	local rc=re:GetHandler()
	if not rc then return false end
	return Duel.IsExistingMatchingCard(s.matchesPinzhenMonster,tp,LOCATION_MZONE,0,1,nil,rc)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,1000)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local rc=re:GetHandler()
	if Duel.NegateActivation(ev) then
		Duel.Recover(tp,1000,REASON_EFFECT)
		-- JP 嬪鎮_口上関数.ERB L53: キョンシーフラグ distinguishes 59725/59726/59727 voice wording in EraDuel_99635_trigger
		local isJiangshi=(rc and rc:IsCode(59725,59726,59727)) and 1 or 0
		Era.Trigger(c,"trigger",rc,isJiangshi,c)
	end
end

function s.killedByPinzhen(c,tp)
	if not Era.PinzhenIsNonZombieFemale(c) then return false end
	if c:IsReason(REASON_BATTLE) then
		local rc=c:GetReasonCard()
		return rc and rc:IsSetCard(SET_PINZHEN) and rc:IsControler(tp)
	end
	if c:IsReason(REASON_EFFECT) then
		local re=c:GetReasonEffect()
		if not re then return false end
		local rh=re:GetHandler()
		return rh and rh:IsSetCard(SET_PINZHEN) and c:GetReasonPlayer()==tp
	end
	return false
end
function s.revcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(s.killedByPinzhen,1,nil,tp)
end
function s.revfilter(c,e,tp,codes)
	if not (Era.PinzhenIsNonZombieFemale(c) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)) then return false end
	for _,code in ipairs(codes) do
		if c:IsCode(code) or c:GetOriginalCode()==code then return true end
	end
	return false
end
function s.revtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local killed=eg:Filter(s.killedByPinzhen,nil,tp)
	local codes={}
	for tc in aux.Next(killed) do
		codes[#codes+1]=tc:GetOriginalCode()
	end
	e:SetLabel(table.unpack(codes))
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,PLAYER_ALL,LOCATION_GRAVE)
end
function s.revop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local codes={e:GetLabel()}
	if #codes==0 then return end
	if not Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.revfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,e,tp,codes) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local sc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.revfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,e,tp,codes):GetFirst()
	if sc and Era.PinzhenReviveVessel(c,sc,tp) then
		Era.Trigger(c,"gaineffect",sc,0,c)
	end
end
